using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Kosmos.Modding;

/// <summary>
/// Tłumaczy IL jednej metody na rozkazy interpretera. IL nie mówi, czy "add"
/// dodaje int, czy double, więc trzeba przejść po kodzie i pamiętać typy
/// wartości na stosie.
/// </summary>
sealed class Compiler
{
    readonly ModMethod method;
    readonly ModProgram program;
    readonly ModModule module;
    readonly Generics context;
    readonly MethodBodyBlock body;
    readonly ModType[] locals;
    readonly ModType[] slots;               // parametry, potem zmienne
    readonly List<Instruction> code = [];
    readonly int[] places;                  // bajt IL -> numer rozkazu
    readonly Dictionary<int, ModType[]> stackAt = [];
    List<ModType> stack = [];
    int deepest;
    ModType? constrained;

    public Compiler(ModMethod method)
    {
        this.method = method;
        program = method.Owner.Program;
        module = method.Owner.Module
            ?? throw new UnsupportedException($"{method}");
        int address = module.Reader.GetMethodDefinition(method.Handle)
            .RelativeVirtualAddress;
        if (address == 0) throw new UnsupportedException($"{method}");
        body = module.Body(address);
        context = new(method.Owner.Arguments, method.Arguments);
        locals = body.LocalSignature.IsNil
            ? []
            : [.. module.Reader
                .GetStandaloneSignature(body.LocalSignature)
                .DecodeLocalSignature(module, context)];
        ModType[] self = method.IsStatic
            ? []
            : [method.Owner.IsValue
                ? program.AddressOf(method.Owner)
                : method.Owner];
        slots = [.. self, .. method.Parameters, .. locals];
        places = new int[body.GetILReader().Length + 1];
    }

    ModType Int => program.Named("System.Int32");
    ModType Object => program.Object;

    public Code Compile()
    {
        foreach (ExceptionRegion region in body.ExceptionRegions)
        {
            if (region.Kind == ExceptionRegionKind.Filter)
                throw new UnsupportedException("catch z \"when\"");
            stackAt[region.HandlerOffset] =
                region.Kind == ExceptionRegionKind.Catch
                    ? [module.Type(region.CatchType, context)]
                    : [];
        }

        BlobReader reader = body.GetILReader();
        bool reachable = true;
        while (reader.RemainingBytes > 0)
        {
            int offset = reader.Offset;
            places[offset] = code.Count;
            if (stackAt.TryGetValue(offset, out ModType[]? known))
                stack = [.. known];
            else if (!reachable)
                stack = [];
            reachable = Translate(ref reader);
        }
        places[^1] = code.Count;
        PointJumps();
        return new(
            [.. code], Handlers(), locals, slots.Length + deepest + 2);
    }

    // Skoki mają na razie adresy w IL.
    void PointJumps()
    {
        for (int i = 0; i < code.Count; i++)
        {
            Instruction jump = code[i];
            if (jump.Op is Op.Leave
                or >= Op.Jump and <= Op.JumpUnlessGreaterInt)
                jump.A = places[jump.A];
            if (jump.Op == Op.Switch)
                jump.Ref = Array.ConvertAll(
                    (int[])jump.Ref!, target => places[target]);
            code[i] = jump;
        }
    }

    Handler[] Handlers() =>
    [
        .. body.ExceptionRegions.Select(region => new Handler(
            region.Kind,
            places[region.TryOffset],
            places[region.TryOffset + region.TryLength],
            places[region.HandlerOffset],
            places[region.HandlerOffset + region.HandlerLength],
            region.CatchType.IsNil
                ? null
                : module.Type(region.CatchType, context))),
    ];

    void Emit(Op op, int a = 0, object? reference = null, long bits = 0) =>
        code.Add(new() { Op = op, A = a, Ref = reference, Bits = bits });

    // Wersje "Struct" stoją w Op zaraz za zwykłymi, a za nimi "Number".
    void EmitFor(ModType type, Op op, int a = 0, object? reference = null) =>
        Emit(
            type.Kind == Kind.Struct ? op + 1
                : IsNumber(type) && HasNumberForm(op) ? op + 2
                : op,
            a, reference);

    static bool IsNumber(ModType type) =>
        type.Kind is > Kind.Void and < Kind.Ref;

    static bool HasNumberForm(Op op) => op
        is Op.LoadSlot or Op.StoreSlot or Op.LoadField or Op.StoreField
        or Op.LoadElement or Op.StoreElement;

    // Struktura, z której następny rozkaz tylko czyta, nie musi być kopią.
    // Skok prosto do tego rozkazu niczego nie psuje, bo oba zostają.
    void ReadInPlace()
    {
        if (code.Count == 0) return;
        Instruction last = code[^1];
        bool copies = last.Op is Op.LoadSlotStruct or Op.LoadFieldStruct
            or Op.LoadStaticStruct or Op.LoadTargetStruct
            or Op.LoadElementStruct;
        if (!copies) return;
        last.Op--;
        code[^1] = last;
    }

    void Push(ModType type)
    {
        stack.Add(type);
        deepest = Math.Max(deepest, stack.Count);
    }

    ModType Pop()
    {
        if (stack.Count == 0)
            throw new InvalidDataException($"zepsuty kod w {method}");
        ModType top = stack[^1];
        stack.RemoveAt(stack.Count - 1);
        return top;
    }

    void Constant(ModType type, Value value)
    {
        Emit(
            value.Ref == null && IsNumber(type)
                ? Op.ConstantNumber : Op.Constant,
            0, value.Ref, value.Bits);
        Push(type);
    }

    void Constant(long value) => Constant(Int, Value.From(value));

    /// <returns>Czy kod biegnie dalej do następnego rozkazu.</returns>
    bool Translate(ref BlobReader reader)
    {
        int first = reader.ReadByte();
        var opcode = (ILOpCode)(first == 0xFE
            ? 0xFE00 | reader.ReadByte()
            : first);
        if (opcode != ILOpCode.Constrained && IsJump(opcode))
            return Jump(opcode, ref reader);
        switch (opcode)
        {
            case ILOpCode.Nop:
            case ILOpCode.Volatile:
            case ILOpCode.Readonly:
            case ILOpCode.Tail:
                break;
            case ILOpCode.Unaligned:
                reader.ReadByte();
                break;
            case ILOpCode.Constrained:
                constrained = Type(ref reader);
                break;
            case ILOpCode.Pop:
                Pop();
                Emit(Op.Pop);
                break;
            case ILOpCode.Dup:
                Push(stack[^1]);
                EmitFor(stack[^1], Op.Duplicate);
                break;

            case ILOpCode.Ldnull:
                Constant(Object, default);
                break;
            case >= ILOpCode.Ldc_i4_m1 and <= ILOpCode.Ldc_i4_8:
                // Różnica samych ILOpCode zgubiłaby znak przy -1.
                Constant((int)opcode - (int)ILOpCode.Ldc_i4_0);
                break;
            case ILOpCode.Ldc_i4_s:
                Constant(reader.ReadSByte());
                break;
            case ILOpCode.Ldc_i4:
                Constant(reader.ReadInt32());
                break;
            case ILOpCode.Ldc_i8:
                Constant(
                    program.Named("System.Int64"),
                    Value.From(reader.ReadInt64()));
                break;
            case ILOpCode.Ldc_r4:
                Constant(
                    program.Named("System.Single"),
                    Value.From(reader.ReadSingle()));
                break;
            case ILOpCode.Ldc_r8:
                Constant(
                    program.Named("System.Double"),
                    Value.From(reader.ReadDouble()));
                break;
            case ILOpCode.Ldstr:
                string text = module.Reader.GetUserString(
                    MetadataTokens.UserStringHandle(
                        reader.ReadInt32() & 0xFFFFFF));
                Constant(program.Named("System.String"), Value.From(text));
                break;
            case ILOpCode.Ldtoken:
                LoadToken(Token(ref reader));
                break;

            case >= ILOpCode.Ldarg_0 and <= ILOpCode.Ldarg_3:
                LoadSlot(opcode - ILOpCode.Ldarg_0);
                break;
            case ILOpCode.Ldarg_s:
                LoadSlot(reader.ReadByte());
                break;
            case ILOpCode.Ldarg:
                LoadSlot(reader.ReadUInt16());
                break;
            case ILOpCode.Ldarga_s:
                SlotAddress(reader.ReadByte());
                break;
            case ILOpCode.Ldarga:
                SlotAddress(reader.ReadUInt16());
                break;
            case ILOpCode.Starg_s:
                StoreSlot(reader.ReadByte());
                break;
            case ILOpCode.Starg:
                StoreSlot(reader.ReadUInt16());
                break;
            case >= ILOpCode.Ldloc_0 and <= ILOpCode.Ldloc_3:
                LoadSlot(method.Slots + (opcode - ILOpCode.Ldloc_0));
                break;
            case ILOpCode.Ldloc_s:
                LoadSlot(method.Slots + reader.ReadByte());
                break;
            case ILOpCode.Ldloc:
                LoadSlot(method.Slots + reader.ReadUInt16());
                break;
            case ILOpCode.Ldloca_s:
                SlotAddress(method.Slots + reader.ReadByte());
                break;
            case ILOpCode.Ldloca:
                SlotAddress(method.Slots + reader.ReadUInt16());
                break;
            case >= ILOpCode.Stloc_0 and <= ILOpCode.Stloc_3:
                StoreSlot(method.Slots + (opcode - ILOpCode.Stloc_0));
                break;
            case ILOpCode.Stloc_s:
                StoreSlot(method.Slots + reader.ReadByte());
                break;
            case ILOpCode.Stloc:
                StoreSlot(method.Slots + reader.ReadUInt16());
                break;

            case ILOpCode.Ldfld:
                LoadField(Field(ref reader));
                break;
            case ILOpCode.Ldflda:
                FieldAddress(Field(ref reader));
                break;
            case ILOpCode.Stfld:
                StoreField(Field(ref reader));
                break;
            case ILOpCode.Ldsfld:
                LoadStatic(Token(ref reader));
                break;
            case ILOpCode.Ldsflda:
                ModField pointed = Field(ref reader);
                Emit(Op.StaticAddress, pointed.Index, pointed.Owner);
                Push(program.AddressOf(pointed.Type));
                break;
            case ILOpCode.Stsfld:
                ModField stored = Field(ref reader);
                Pop();
                ReadInPlace();
                EmitFor(
                    stored.Type, Op.StoreStatic, stored.Index, stored.Owner);
                break;

            case ILOpCode.Ldobj:
                LoadTarget(Type(ref reader));
                break;
            case ILOpCode.Stobj:
                StoreTarget(Type(ref reader));
                break;
            case ILOpCode.Initobj:
                Pop();
                Emit(Op.ClearTarget, 0, Type(ref reader));
                break;
            case >= ILOpCode.Ldind_i1 and <= ILOpCode.Ldind_ref:
                LoadTarget(Indirect(opcode));
                break;
            case >= ILOpCode.Stind_ref and <= ILOpCode.Stind_r8:
            case ILOpCode.Stind_i:
                StoreTarget(Object);
                break;

            case ILOpCode.Newarr:
                ModType element = Type(ref reader);
                Pop();
                Emit(Op.NewArray, 0, program.ArrayOf(element));
                Push(program.ArrayOf(element));
                break;
            case ILOpCode.Ldlen:
                Pop();
                Emit(Op.ArrayLength);
                Push(program.Named("System.IntPtr"));
                break;
            case ILOpCode.Ldelema:
                ModType target = Type(ref reader);
                Pop();
                Pop();
                Emit(Op.ElementAddress);
                Push(program.AddressOf(target));
                break;
            case ILOpCode.Ldelem:
                LoadElement(Type(ref reader));
                break;
            case >= ILOpCode.Ldelem_i1 and <= ILOpCode.Ldelem_ref:
                LoadElement(IndirectElement(opcode));
                break;
            case ILOpCode.Stelem:
                StoreElement(Type(ref reader));
                break;
            case >= ILOpCode.Stelem_i and <= ILOpCode.Stelem_r8:
                StoreElement(Int);
                break;
            case ILOpCode.Stelem_ref:
                StoreElement(Object);
                break;

            case ILOpCode.Neg:
                Unary(UnaryOp.Negate);
                break;
            case ILOpCode.Not:
                Unary(UnaryOp.Not);
                break;

            case ILOpCode.Call:
                Call(Method(ref reader), isVirtual: false);
                break;
            case ILOpCode.Callvirt:
                Call(Method(ref reader), isVirtual: true);
                break;
            case ILOpCode.Newobj:
                New(Method(ref reader));
                break;
            case ILOpCode.Ldftn:
                Emit(Op.LoadFunction, 0, Method(ref reader));
                Push(Object);
                break;
            case ILOpCode.Ldvirtftn:
                Pop();
                Emit(Op.LoadVirtualFunction, 0, Method(ref reader));
                Push(Object);
                break;
            case ILOpCode.Ret:
                ReadInPlace();
                Emit(Op.Return, method.Result.Kind == Kind.Void ? 0 : 1);
                return false;

            case ILOpCode.Box:
                ModType boxed = Type(ref reader);
                Pop();
                if (boxed.IsValue) Emit(Op.Box, 0, boxed);
                Push(Object);
                break;
            case ILOpCode.Unbox:
                ModType inside = Type(ref reader);
                Pop();
                Emit(Op.Unbox, 0, inside);
                Push(program.AddressOf(inside));
                break;
            case ILOpCode.Unbox_any:
                ModType wanted = Type(ref reader);
                Pop();
                Emit(wanted.IsValue ? Op.UnboxAny : Op.Cast, 0, wanted);
                Push(wanted);
                break;
            case ILOpCode.Castclass:
                ModType cast = Type(ref reader);
                Pop();
                Emit(Op.Cast, 0, cast);
                Push(cast);
                break;
            case ILOpCode.Isinst:
                ModType tested = Type(ref reader);
                Pop();
                Emit(Op.IsInstance, 0, tested);
                Push(Object);
                break;

            case ILOpCode.Throw:
                Emit(Op.Throw);
                return false;
            case ILOpCode.Rethrow:
                Emit(Op.Rethrow);
                return false;
            case ILOpCode.Endfinally:
                Emit(Op.EndFinally);
                return false;

            default:
                if (!Conversion(opcode) && !Calculation(opcode))
                    throw new UnsupportedException(
                        $"rozkaz {opcode} w {method}");
                break;
        }
        return true;
    }

    static EntityHandle Token(ref BlobReader reader) =>
        MetadataTokens.EntityHandle(reader.ReadInt32());

    ModType Type(ref BlobReader reader) =>
        module.Type(Token(ref reader), context);

    ModField Field(ref BlobReader reader) =>
        module.Field(Token(ref reader), context);

    ModMethod Method(ref BlobReader reader) =>
        module.Method(Token(ref reader), context);

    // Tablicę stałych kompilator wypełnia z pola z gotowymi bajtami.
    void LoadToken(EntityHandle handle)
    {
        Constant(Object, Value.From((object)(
            handle.Kind == HandleKind.FieldDefinition
                ? module.Field(handle, context)
                : module.Type(handle, context))));
    }

    void LoadSlot(int slot)
    {
        EmitFor(slots[slot], Op.LoadSlot, slot);
        Push(slots[slot]);
    }

    void SlotAddress(int slot)
    {
        Emit(Op.SlotAddress, slot);
        Push(program.AddressOf(slots[slot]));
    }

    void StoreSlot(int slot)
    {
        Pop();
        ReadInPlace();
        EmitFor(slots[slot], Op.StoreSlot, slot);
    }

    // Struktura może leżeć na stosie albo być podana adresem.
    void Follow(int depth)
    {
        if (stack[^(depth + 1)].Kind == Kind.Address)
            Emit(Op.Follow, depth);
    }

    void LoadField(ModField field)
    {
        if (field.IsStatic)
            throw new UnsupportedException($"{field.Owner}.{field.Name}");
        ReadInPlace();
        Follow(0);
        Pop();
        EmitFor(field.Type, Op.LoadField, field.Index);
        Push(field.Type);
    }

    void FieldAddress(ModField field)
    {
        Follow(0);
        Pop();
        Emit(Op.FieldAddress, field.Index);
        Push(program.AddressOf(field.Type));
    }

    void StoreField(ModField field)
    {
        ReadInPlace();
        Follow(1);
        Pop();
        Pop();
        EmitFor(field.Type, Op.StoreField, field.Index);
    }

    void LoadStatic(EntityHandle handle)
    {
        // string.Empty to pole typu, którego treści nie mamy.
        if (handle.Kind == HandleKind.MemberReference
            && module.NameOf(handle) == "Empty"
            && module.Type(
                module.Reader.GetMemberReference(
                    (MemberReferenceHandle)handle).Parent, context)
                is { Name: "System.String" } text)
        {
            Constant(text, Value.From(""));
            return;
        }
        ModField field = module.Field(handle, context);
        EmitFor(field.Type, Op.LoadStatic, field.Index, field.Owner);
        Push(field.Type);
    }

    void LoadTarget(ModType type)
    {
        Pop();
        EmitFor(type, Op.LoadTarget);
        Push(type);
    }

    void StoreTarget(ModType type)
    {
        Pop();
        Pop();
        ReadInPlace();
        EmitFor(type, Op.StoreTarget);
    }

    void LoadElement(ModType type)
    {
        Pop();
        Pop();
        EmitFor(type, Op.LoadElement);
        Push(type);
    }

    void StoreElement(ModType type)
    {
        Pop();
        Pop();
        Pop();
        ReadInPlace();
        EmitFor(type, Op.StoreElement);
    }

    ModType Indirect(ILOpCode opcode) => opcode switch
    {
        ILOpCode.Ldind_ref => Object,
        ILOpCode.Ldind_i8  => program.Named("System.Int64"),
        ILOpCode.Ldind_i   => program.Named("System.IntPtr"),
        ILOpCode.Ldind_r4  => program.Named("System.Single"),
        ILOpCode.Ldind_r8  => program.Named("System.Double"),
        _                  => Int,
    };

    ModType IndirectElement(ILOpCode opcode) => opcode switch
    {
        ILOpCode.Ldelem_ref => Object,
        ILOpCode.Ldelem_i8  => program.Named("System.Int64"),
        ILOpCode.Ldelem_i   => program.Named("System.IntPtr"),
        ILOpCode.Ldelem_r4  => program.Named("System.Single"),
        ILOpCode.Ldelem_r8  => program.Named("System.Double"),
        _                   => Int,
    };

    static bool IsJump(ILOpCode opcode) => opcode
        is >= ILOpCode.Br_s and <= ILOpCode.Switch
        or ILOpCode.Leave or ILOpCode.Leave_s;

    bool Jump(ILOpCode opcode, ref BlobReader reader)
    {
        if (opcode == ILOpCode.Switch)
        {
            Switch(ref reader);
            return true;
        }
        bool isShort = opcode is <= ILOpCode.Blt_un_s or ILOpCode.Leave_s;
        int distance = isShort ? reader.ReadSByte() : reader.ReadInt32();
        int target = reader.Offset + distance;
        if (opcode is ILOpCode.Leave or ILOpCode.Leave_s)
        {
            stack = [];
            Emit(Op.Leave, target);
            Remember(target);
            return false;
        }
        if (isShort) opcode += ILOpCode.Br - ILOpCode.Br_s;
        (Op jump, int compared) = opcode switch
        {
            ILOpCode.Br      => (Op.Jump, 0),
            ILOpCode.Brtrue  => (Op.JumpIf, 0),
            ILOpCode.Brfalse => (Op.JumpUnless, 0),
            _                => CompareAndJump(opcode),
        };
        if (jump is Op.JumpIf or Op.JumpUnless) Pop();
        Emit(jump, target, null, compared);
        Remember(target);
        return jump != Op.Jump;
    }

    // "Skocz, gdy a >= b" to "nie skacz, gdy a < b"; przy NaN zaprzeczenie
    // zamienia też wersję zwykłą i "un".
    (BinaryOp Op, bool Negated) Comparison(ILOpCode opcode, Number number)
    {
        bool isFraction = number is Number.Float or Number.Double;
        return opcode switch
        {
            ILOpCode.Beq    => (BinaryOp.Equal, false),
            ILOpCode.Bne_un => (BinaryOp.Equal, true),
            ILOpCode.Bgt    => (BinaryOp.Greater, false),
            ILOpCode.Bgt_un => (BinaryOp.GreaterUnsigned, false),
            ILOpCode.Blt    => (BinaryOp.Less, false),
            ILOpCode.Blt_un => (BinaryOp.LessUnsigned, false),
            ILOpCode.Bge => (isFraction
                ? BinaryOp.LessUnsigned : BinaryOp.Less, true),
            ILOpCode.Bge_un => (isFraction
                ? BinaryOp.Less : BinaryOp.LessUnsigned, true),
            ILOpCode.Ble => (isFraction
                ? BinaryOp.GreaterUnsigned : BinaryOp.Greater, true),
            ILOpCode.Ble_un => (isFraction
                ? BinaryOp.Greater : BinaryOp.GreaterUnsigned, true),
            _ => throw new UnsupportedException($"rozkaz {opcode}"),
        };
    }

    // Zdejmuje oba porównywane składniki i daje gotowy rozkaz skoku.
    (Op Jump, int Compared) CompareAndJump(ILOpCode opcode)
    {
        Pop();
        // Jak w Binary: rodzaj działania wynika z pierwszego składnika.
        Number number = Arithmetic.NumberOf(Pop().Kind);
        (BinaryOp op, bool negated) = Comparison(opcode, number);
        Op jump = (op, number) switch
        {
            (BinaryOp.Equal, Number.Int)   => Op.JumpIfEqualInt,
            (BinaryOp.Less, Number.Int)    => Op.JumpIfLessInt,
            (BinaryOp.Greater, Number.Int) => Op.JumpIfGreaterInt,
            _                              => Op.JumpIfCompared,
        };
        return (negated ? jump + 1 : jump, Arithmetic.Code(op, number));
    }

    void Switch(ref BlobReader reader)
    {
        Pop();
        int count = reader.ReadInt32();
        if (count < 0 || count > reader.RemainingBytes / 4)
            throw new InvalidDataException($"zepsuty kod w {method}");
        var targets = new int[count];
        for (int i = 0; i < count; i++) targets[i] = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            targets[i] += reader.Offset;
            Remember(targets[i]);
        }
        Emit(Op.Switch, 0, targets);
    }

    void Remember(int target)
    {
        if (target < 0 || target >= places.Length - 1)
            throw new InvalidDataException($"zepsuty kod w {method}");
        stackAt.TryAdd(target, [.. stack]);
    }

    void Unary(UnaryOp op) => Emit(
        Op.Unary,
        Arithmetic.Code(op, Arithmetic.NumberOf(stack[^1].Kind)));

    void Binary(BinaryOp op, ModType? result = null)
    {
        Pop();
        // O rodzaju działania decyduje pierwszy składnik, bo drugi przy
        // przesunięciu jest zawsze int.
        ModType left = Pop();
        Number number = Arithmetic.NumberOf(left.Kind);
        Emit(
            (op, number) switch
            {
                (BinaryOp.Add, Number.Int)         => Op.AddInt,
                (BinaryOp.Subtract, Number.Int)    => Op.SubtractInt,
                (BinaryOp.Multiply, Number.Int)    => Op.MultiplyInt,
                (BinaryOp.And, Number.Int)         => Op.AndInt,
                (BinaryOp.Add, Number.Double)      => Op.AddDouble,
                (BinaryOp.Subtract, Number.Double) => Op.SubtractDouble,
                (BinaryOp.Multiply, Number.Double) => Op.MultiplyDouble,
                (BinaryOp.Divide, Number.Double)   => Op.DivideDouble,
                _                                  => Op.Binary,
            },
            Arithmetic.Code(op, number));
        Push(result ?? left);
    }

    bool Calculation(ILOpCode opcode)
    {
        BinaryOp? op = opcode switch
        {
            ILOpCode.Add        => BinaryOp.Add,
            ILOpCode.Sub        => BinaryOp.Subtract,
            ILOpCode.Mul        => BinaryOp.Multiply,
            ILOpCode.Div        => BinaryOp.Divide,
            ILOpCode.Div_un     => BinaryOp.DivideUnsigned,
            ILOpCode.Rem        => BinaryOp.Remainder,
            ILOpCode.Rem_un     => BinaryOp.RemainderUnsigned,
            ILOpCode.And        => BinaryOp.And,
            ILOpCode.Or         => BinaryOp.Or,
            ILOpCode.Xor        => BinaryOp.Xor,
            ILOpCode.Shl        => BinaryOp.ShiftLeft,
            ILOpCode.Shr        => BinaryOp.ShiftRight,
            ILOpCode.Shr_un     => BinaryOp.ShiftRightUnsigned,
            ILOpCode.Add_ovf    => BinaryOp.AddChecked,
            ILOpCode.Add_ovf_un => BinaryOp.AddCheckedUnsigned,
            ILOpCode.Sub_ovf    => BinaryOp.SubtractChecked,
            ILOpCode.Sub_ovf_un => BinaryOp.SubtractCheckedUnsigned,
            ILOpCode.Mul_ovf    => BinaryOp.MultiplyChecked,
            ILOpCode.Mul_ovf_un => BinaryOp.MultiplyCheckedUnsigned,
            ILOpCode.Ceq        => BinaryOp.Equal,
            ILOpCode.Cgt        => BinaryOp.Greater,
            ILOpCode.Cgt_un     => BinaryOp.GreaterUnsigned,
            ILOpCode.Clt        => BinaryOp.Less,
            ILOpCode.Clt_un     => BinaryOp.LessUnsigned,
            _                   => null,
        };
        if (op is not { } known) return false;
        Binary(known, known >= BinaryOp.Equal ? Int : null);
        return true;
    }

    bool Conversion(ILOpCode opcode)
    {
        const int isChecked = Arithmetic.Checked;
        const int unsigned = Arithmetic.Checked | Arithmetic.FromUnsigned;
        (string Target, int Flags)? found = opcode switch
        {
            ILOpCode.Conv_i1 => ("SByte", 0),
            ILOpCode.Conv_u1 => ("Byte", 0),
            ILOpCode.Conv_i2 => ("Int16", 0),
            ILOpCode.Conv_u2 => ("UInt16", 0),
            ILOpCode.Conv_i4 => ("Int32", 0),
            ILOpCode.Conv_u4 => ("UInt32", 0),
            ILOpCode.Conv_i8 or ILOpCode.Conv_i => ("Int64", 0),
            ILOpCode.Conv_u8 or ILOpCode.Conv_u => ("UInt64", 0),
            ILOpCode.Conv_r4 => ("Single", 0),
            ILOpCode.Conv_r8 => ("Double", 0),
            ILOpCode.Conv_r_un => ("Double", Arithmetic.FromUnsigned),
            ILOpCode.Conv_ovf_i1 => ("SByte", isChecked),
            ILOpCode.Conv_ovf_u1 => ("Byte", isChecked),
            ILOpCode.Conv_ovf_i2 => ("Int16", isChecked),
            ILOpCode.Conv_ovf_u2 => ("UInt16", isChecked),
            ILOpCode.Conv_ovf_i4 => ("Int32", isChecked),
            ILOpCode.Conv_ovf_u4 => ("UInt32", isChecked),
            ILOpCode.Conv_ovf_i8 or ILOpCode.Conv_ovf_i =>
                ("Int64", isChecked),
            ILOpCode.Conv_ovf_u8 or ILOpCode.Conv_ovf_u =>
                ("UInt64", isChecked),
            ILOpCode.Conv_ovf_i1_un => ("SByte", unsigned),
            ILOpCode.Conv_ovf_u1_un => ("Byte", unsigned),
            ILOpCode.Conv_ovf_i2_un => ("Int16", unsigned),
            ILOpCode.Conv_ovf_u2_un => ("UInt16", unsigned),
            ILOpCode.Conv_ovf_i4_un => ("Int32", unsigned),
            ILOpCode.Conv_ovf_u4_un => ("UInt32", unsigned),
            ILOpCode.Conv_ovf_i8_un or ILOpCode.Conv_ovf_i_un =>
                ("Int64", unsigned),
            ILOpCode.Conv_ovf_u8_un or ILOpCode.Conv_ovf_u_un =>
                ("UInt64", unsigned),
            _ => null,
        };
        if (found is not var (name, flags)) return false;
        ModType target = program.Named($"System.{name}");
        Number from = Arithmetic.NumberOf(Pop().Kind);
        if (from == Number.Reference)
            throw new UnsupportedException($"wskaźniki w {method}");
        bool isPlain = flags == 0 && from == Number.Int
            && target.Kind == Kind.Double;
        Emit(
            isPlain ? Op.IntToDouble : Op.Convert,
            Arithmetic.Code(target.Kind, from) | flags);
        Push(target);
        return true;
    }

    void Call(ModMethod called, bool isVirtual)
    {
        ModType? on = constrained;
        constrained = null;
        for (int i = 0; i < called.Parameters.Length; i++) Pop();
        if (!called.IsStatic) Pop();
        int self = called.Parameters.Length;

        // Konstruktor Bcl.Exception woła konstruktor System.Exception,
        // czyli dla interpretera sam siebie.
        bool isBaseOfItself = called.Name == ".ctor"
            && called.Owner == method.Owner && method.Name == ".ctor"
            && called.Owner.Name == "System.Exception" && called.Slots == 1;
        if (isBaseOfItself)
        {
            Emit(Op.Pop);
            return;
        }
        if (on != null)
        {
            if (called.IsStatic)
                throw new UnsupportedException("statyczne metody interfejsów");
            called = Constrain(on, called, self, ref isVirtual);
        }
        if (called.Owner.IsDelegate && called.Name == "Invoke")
        {
            Emit(Op.CallDelegate, called.Slots, called);
        }
        else
        {
            InitializeFor(called);
            Emit(
                isVirtual && called.IsVirtual ? Op.CallVirtual
                    : called.Native != null ? Op.CallNative
                    : Op.Call,
                called.Slots, called);
        }
        if (called.Result.Kind != Kind.Void) Push(called.Result);
    }

    // Wywołanie na T: "this" to adres, a nie wiadomo z góry, czy wartości.
    ModMethod Constrain(
        ModType on, ModMethod called, int self, ref bool isVirtual)
    {
        if (!on.IsValue)
        {
            Emit(Op.Follow, self);
            return called;
        }
        ModMethod found = on.Resolve(called);
        if (found.Owner == on)
        {
            isVirtual = false;
            return found;
        }
        Emit(Op.BoxThis, self, on);
        return called;
    }

    // Konstruktor statyczny ma ruszyć przed pierwszym użyciem typu.
    void InitializeFor(ModMethod called)
    {
        bool uses = called.IsStatic || called.Name == ".ctor";
        if (uses && called.Owner != method.Owner
            && called.Owner.Module != null
            && called.Owner.Initializer != null)
            Emit(Op.Initialize, 0, called.Owner);
    }

    void New(ModMethod constructor)
    {
        for (int i = 0; i < constructor.Parameters.Length; i++) Pop();
        ModType type = constructor.Owner;
        if (constructor.Native == null && !type.IsDelegate)
            InitializeFor(constructor);
        Emit(
            type.IsDelegate ? Op.NewDelegate
                : constructor.Native != null && type.Module == null
                    && type != Object ? Op.NewNative
                : type.IsValue ? Op.NewStruct
                : Op.New,
            constructor.Parameters.Length, constructor);
        Push(type);
    }
}
