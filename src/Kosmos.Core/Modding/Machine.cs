using System.Reflection.Metadata;

namespace Kosmos.Modding;

/// <summary>Wyjątek rzucony w modzie, który mod może złapać.</summary>
sealed class ModException(Instance error, string place) : Exception
{
    public Instance Error { get; } = error;

    /// <summary>Metoda, w której powstał.</summary>
    public string Place { get; } = place;
}

/// <summary>Mod przekroczył limit; tego nie da się złapać w modzie.</summary>
sealed class ModStoppedException(string message) : Exception(message);

/// <summary>
/// Wykonuje kod jednego moda w jednym świecie i trzyma cały jego stan. Te
/// same wejścia dają ten sam stan na każdym systemie, bo nic tu nie zależy
/// od procesora, zegara ani od JIT.
/// </summary>
sealed partial class Machine(
    ModProgram program, World world, ModScreen screen)
{
    /// <summary>
    /// Rozkazy na jeden takt; na zwykłym komputerze to kilka milisekund.
    /// </summary>
    public const int MostSteps = 400_000;

    // Nowe wartości na takt: pola obiektów, miejsca tablic i litery.
    const long MostAllocated = 1_000_000;

    const int StackSize = 1 << 16;
    const int DeepestCall = 400;
    const int DeepestStruct = 32;

    readonly Value[] stack = new Value[StackSize];
    readonly Dictionary<ModType, Value[]> statics = [];

    // Ramki czekają na kolejne wywołania na tej samej głębokości.
    readonly Frame?[] frames = new Frame?[DeepestCall + 1];
    int steps, depth;
    long allocated;
    int free;                       // pierwsze wolne miejsce na stosie

    public ModProgram Program => program;
    public World World => world;
    public ModScreen Screen => screen;

    /// <summary>Stan jednego wywołania metody.</summary>
    sealed class Frame
    {
        public ModMethod Method = null!;
        public Code Code = null!;
        public int Start, Bottom, Top, Next;

        // Od którego bloku szukać, gdy wyjątek wyszedł z finally.
        public int FirstHandler;

        public ModException?[]? Caught;

        public void Enter(ModMethod method, Code code, int start)
        {
            Method = method;
            Code = code;
            Start = start;
            Top = Bottom = start + method.Slots + code.Locals.Length;
            FirstHandler = 0;
            Caught = null;
        }
    }

    /// <summary>Zeruje limity; wołać przed każdym taktem.</summary>
    void Refill()
    {
        steps = MostSteps;
        allocated = 0;
        depth = 0;
        free = 0;
    }

    /// <summary>Liczy zużytą pamięć i pilnuje limitu.</summary>
    public void Charge(long size)
    {
        allocated += size;
        if (allocated > MostAllocated)
            throw new ModStoppedException("the mod uses too much memory");
    }

    /// <summary>Wywołuje metodę z funkcji natywnej albo z gry.</summary>
    /// <returns>Wynik; dla void wartość pusta.</returns>
    public Value Call(ModMethod method, params ReadOnlySpan<Value> arguments)
    {
        int start = free;
        Reserve(start + arguments.Length);
        arguments.CopyTo(stack.AsSpan(start));
        try
        {
            Invoke(method, start);
            return method.Result.Kind == Kind.Void ? default : stack[start];
        }
        finally
        {
            free = start;
        }
    }

    /// <summary>
    /// Wywołuje metodę statyczną bez parametrów, która zwraca tekst. Dla
    /// testów, poza światem gry.
    /// </summary>
    public static string Evaluate(
        ModProgram program, string type, string method)
    {
        var machine = new Machine(program, null!, new());
        machine.Refill();
        try
        {
            return machine.Call(program.Named(type).Methods(method)[0]).Text;
        }
        catch (ModException e)
        {
            return $"{e.Error.Type} w {e.Place}: {machine.Text(e.Error)}";
        }
    }

    static void Reserve(int end)
    {
        if (end >= StackSize)
            throw new ModStoppedException("the mod calls itself without end");
    }

    // Parametry leżą od start; wynik trafia w to samo miejsce.
    void Invoke(ModMethod method, int start)
    {
        if (method.Native is { } native)
        {
            free = start + method.Slots;
            stack[start] = native(
                this, method, stack.AsSpan(start, method.Slots));
            return;
        }
        Code code = method.Code;
        Reserve(start + code.FrameSize);
        if (++depth > DeepestCall)
            throw new ModStoppedException("the mod calls itself without end");
        Frame frame = frames[depth] ??= new();
        frame.Enter(method, code, start);
        int first = start + method.Slots;
        if (code.HasPlainLocals)
            stack.AsSpan(first, code.Locals.Length).Clear();
        else
            for (int i = 0; i < code.Locals.Length; i++)
                stack[first + i] = Default(code.Locals[i]);
        Run(frame, 0, 0, code.Instructions.Length);
        depth--;
    }

    // Wykonuje kod od rozkazu next, a wyjątki kieruje do bloków, które
    // w całości leżą między from i to.
    void Run(Frame frame, int next, int from, int to)
    {
        while (true)
        {
            int depthHere = depth;
            try
            {
                Loop(frame, next);
                return;
            }
            catch (Exception e) when (e is not ModStoppedException)
            {
                depth = depthHere;
                next = Handle(frame, Translated(e, frame.Method), from, to);
            }
        }
    }

    // Błędy interpretera to dla moda zwykłe wyjątki .NET.
    ModException Translated(Exception error, ModMethod method)
    {
        if (error is ModException known) return known;
        string name = error switch
        {
            NullReferenceException      => "NullReferenceException",
            IndexOutOfRangeException    => "IndexOutOfRangeException",
            DivideByZeroException       => "DivideByZeroException",
            OverflowException           => "OverflowException",
            InvalidCastException        => "InvalidCastException",
            FormatException             => "FormatException",
            ArgumentOutOfRangeException => "ArgumentOutOfRangeException",
            ArgumentException           => "ArgumentException",
            InvalidOperationException   => "InvalidOperationException",
            UnsupportedException => throw new ModStoppedException(
                error.Message),
            _ => throw new ModStoppedException(
                $"interpreter error: {error.Message}"),
        };
        ModType type = program.Named($"System.{name}");
        Value[] fields = Defaults(type.Fields, 0);
        fields[0] = Value.From(ShortMessage(name));
        return new(new(type, fields), $"{method.Owner.Name}.{method.Name}");
    }

    // Komunikaty .NET zależą od wersji, więc mod dostaje własne.
    static string ShortMessage(string name) => name switch
    {
        "NullReferenceException"      => "Use of null",
        "IndexOutOfRangeException"    => "Index outside the array",
        "DivideByZeroException"       => "Dzielenie przez zero",
        "OverflowException"           => "The number does not fit in the type",
        "InvalidCastException"        => "Wrong type in a cast",
        "FormatException"             => "Bad format",
        "ArgumentOutOfRangeException" => "Argument out of range",
        "ArgumentException"           => "Bad argument",
        _                             => "Niedozwolona operacja",
    };

    /// <returns>Rozkaz, od którego biec dalej.</returns>
    int Handle(Frame frame, ModException error, int from, int to)
    {
        int place = frame.Next;
        // Kod sprzed wyjątku nie doszedł do skoku, który by go policzył.
        Spend(place + 1);
        Handler[] handlers = frame.Code.Handlers;
        for (int i = frame.FirstHandler; i < handlers.Length; i++)
        {
            Handler handler = handlers[i];
            bool covers = place >= handler.TryStart && place < handler.TryEnd
                && handler.Start >= from && handler.End <= to;
            if (!covers) continue;
            if (handler.Kind != ExceptionRegionKind.Catch)
            {
                try
                {
                    RunFinally(frame, i);
                }
                catch (ModException replaced)
                {
                    error = replaced;
                }
            }
            else if (handler.Catches!.Accepts(error.Error.Type))
            {
                frame.Caught ??= new ModException?[handlers.Length];
                frame.Caught[i] = error;
                stack[frame.Bottom] = Value.From(error.Error);
                frame.Top = frame.Bottom + 1;
                frame.FirstHandler = 0;
                return handler.Start;
            }
        }
        frame.FirstHandler = 0;
        throw error;
    }

    void RunFinally(Frame frame, int index)
    {
        Handler handler = frame.Code.Handlers[index];
        int place = frame.Next;
        frame.FirstHandler = 0;
        frame.Top = frame.Bottom;
        bool finished = false;
        try
        {
            Run(frame, handler.Start, handler.Start, handler.End);
            finished = true;
        }
        finally
        {
            frame.Next = place;
            frame.FirstHandler = finished ? 0 : index + 1;
        }
    }

    // Wyjście z try: najpierw wszystkie finally po drodze.
    void Leave(Frame frame, int place, int target)
    {
        Handler[] handlers = frame.Code.Handlers;
        for (int i = 0; i < handlers.Length; i++)
        {
            Handler handler = handlers[i];
            bool leaves = handler.Kind == ExceptionRegionKind.Finally
                && place >= handler.TryStart && place < handler.TryEnd
                && (target < handler.TryStart || target >= handler.TryEnd);
            if (leaves) RunFinally(frame, i);
        }
        frame.Top = frame.Bottom;
    }

    ModException CaughtAt(Frame frame, int place)
    {
        Handler[] handlers = frame.Code.Handlers;
        int index = Array.FindIndex(handlers, handler =>
            handler.Kind == ExceptionRegionKind.Catch
            && place >= handler.Start && place < handler.End);
        return frame.Caught![index]!;
    }

    // Rozkazy liczą się dopiero przy skoku albo powrocie, całym odcinkiem.
    void Spend(int count)
    {
        steps -= count;
        if (steps < 0)
            throw new ModStoppedException("the mod computes for too long");
    }

    // Serce interpretera. Kolejność rozkazów jak w Op.
    void Loop(Frame frame, int next)
    {
        Value[] stack = this.stack;
        Instruction[] code = frame.Code.Instructions;
        int start = frame.Start;
        int top = frame.Top;                // pierwsze wolne miejsce
        int counted = next;                 // stąd zaczyna się odcinek
        while (true)
        {
            ref readonly Instruction now = ref code[next];
            frame.Next = next++;
            switch (now.Op)
            {
                case Op.Skip:
                    break;
                case Op.Pop:
                    top--;
                    break;
                case Op.Duplicate:
                    stack[top] = stack[top - 1];
                    top++;
                    break;
                case Op.DuplicateStruct:
                    stack[top] = Copy(stack[top - 1]);
                    top++;
                    break;
                case Op.Constant:
                    stack[top].Bits = now.Bits;
                    stack[top++].Ref = now.Ref;
                    break;

                case Op.ConstantNumber:
                    PutNumber(ref stack[top++], now.Bits);
                    break;

                case Op.LoadSlot:
                    stack[top++] = stack[start + now.A];
                    break;
                case Op.LoadSlotStruct:
                    stack[top++] = Copy(stack[start + now.A]);
                    break;
                case Op.LoadSlotNumber:
                    PutNumber(ref stack[top++], stack[start + now.A].Bits);
                    break;
                case Op.StoreSlot:
                    stack[start + now.A] = stack[--top];
                    break;
                case Op.StoreSlotStruct:
                    Overwrite(stack[start + now.A], stack[--top]);
                    break;
                case Op.StoreSlotNumber:
                    stack[start + now.A].Bits = stack[--top].Bits;
                    break;
                case Op.SlotAddress:
                    stack[top++] = Value.Address(stack, start + now.A);
                    break;

                case Op.LoadField:
                    stack[top - 1] = FieldsAt(top - 1)[now.A];
                    break;
                case Op.LoadFieldStruct:
                    stack[top - 1] = Copy(FieldsAt(top - 1)[now.A]);
                    break;
                case Op.LoadFieldNumber:
                    PutNumber(
                        ref stack[top - 1], FieldsAt(top - 1)[now.A].Bits);
                    break;
                case Op.StoreField:
                    top -= 2;
                    FieldsAt(top)[now.A] = stack[top + 1];
                    break;
                case Op.StoreFieldStruct:
                    top -= 2;
                    Overwrite(FieldsAt(top)[now.A], stack[top + 1]);
                    break;
                case Op.StoreFieldNumber:
                    top -= 2;
                    FieldsAt(top)[now.A].Bits = stack[top + 1].Bits;
                    break;
                case Op.FieldAddress:
                    stack[top - 1] =
                        Value.Address(FieldsAt(top - 1), now.A);
                    break;
                case Op.Follow:
                    stack[top - 1 - now.A] = stack[top - 1 - now.A].Target;
                    break;

                case Op.LoadStatic:
                    frame.Top = top;
                    stack[top++] = Statics((ModType)now.Ref!, top)[now.A];
                    break;
                case Op.LoadStaticStruct:
                    stack[top++] =
                        Copy(Statics((ModType)now.Ref!, top)[now.A]);
                    break;
                case Op.StoreStatic:
                    Statics((ModType)now.Ref!, top)[now.A] = stack[top - 1];
                    top--;
                    break;
                case Op.StoreStaticStruct:
                    Overwrite(
                        Statics((ModType)now.Ref!, top)[now.A],
                        stack[top - 1]);
                    top--;
                    break;
                case Op.StaticAddress:
                    stack[top++] = Value.Address(
                        Statics((ModType)now.Ref!, top), now.A);
                    break;

                case Op.LoadTarget:
                    stack[top - 1] = stack[top - 1].Target;
                    break;
                case Op.LoadTargetStruct:
                    stack[top - 1] = Copy(stack[top - 1].Target);
                    break;
                case Op.StoreTarget:
                    top -= 2;
                    stack[top].Target = stack[top + 1];
                    break;
                case Op.StoreTargetStruct:
                    top -= 2;
                    Overwrite(stack[top].Target, stack[top + 1]);
                    break;
                case Op.ClearTarget:
                    Clear(ref stack[--top].Target, (ModType)now.Ref!);
                    break;

                case Op.NewArray:
                    stack[top - 1] = Value.From(NewArray(
                        (ModType)now.Ref!, stack[top - 1].Bits));
                    break;
                case Op.ArrayLength:
                    stack[top - 1] = Value.From(
                        (long)ItemsAt(top - 1).Length);
                    break;
                case Op.LoadElement:
                    top--;
                    stack[top - 1] = ItemsAt(top - 1)[stack[top].Bits];
                    break;
                case Op.LoadElementStruct:
                    top--;
                    stack[top - 1] =
                        Copy(ItemsAt(top - 1)[stack[top].Bits]);
                    break;
                case Op.LoadElementNumber:
                    top--;
                    PutNumber(
                        ref stack[top - 1],
                        ItemsAt(top - 1)[stack[top].Bits].Bits);
                    break;
                case Op.StoreElement:
                    top -= 3;
                    ItemsAt(top)[stack[top + 1].Bits] = stack[top + 2];
                    break;
                case Op.StoreElementStruct:
                    top -= 3;
                    Overwrite(
                        ItemsAt(top)[stack[top + 1].Bits], stack[top + 2]);
                    break;
                case Op.StoreElementNumber:
                    top -= 3;
                    ItemsAt(top)[stack[top + 1].Bits].Bits =
                        stack[top + 2].Bits;
                    break;
                case Op.ElementAddress:
                    top--;
                    Value[] items = ItemsAt(top - 1);
                    if ((ulong)stack[top].Bits >= (ulong)items.Length)
                        throw new IndexOutOfRangeException();
                    stack[top - 1] = Value.Address(items, stack[top].Bits);
                    break;

                case Op.Binary:
                    top--;
                    Arithmetic.Apply(now.A, ref stack[top - 1], stack[top]);
                    break;
                case Op.Unary:
                    Arithmetic.Apply(now.A, ref stack[top - 1]);
                    break;
                case Op.Convert:
                    Arithmetic.Convert(now.A, ref stack[top - 1]);
                    break;

                case Op.AddInt:
                    top--;
                    stack[top - 1].Bits = stack[top - 1].Int + stack[top].Int;
                    break;
                case Op.SubtractInt:
                    top--;
                    stack[top - 1].Bits = stack[top - 1].Int - stack[top].Int;
                    break;
                case Op.MultiplyInt:
                    top--;
                    stack[top - 1].Bits = stack[top - 1].Int * stack[top].Int;
                    break;
                case Op.AndInt:
                    top--;
                    stack[top - 1].Bits = stack[top - 1].Int & stack[top].Int;
                    break;
                case Op.AddDouble:
                    top--;
                    stack[top - 1].Double += stack[top].Double;
                    break;
                case Op.SubtractDouble:
                    top--;
                    stack[top - 1].Double -= stack[top].Double;
                    break;
                case Op.MultiplyDouble:
                    top--;
                    stack[top - 1].Double *= stack[top].Double;
                    break;
                case Op.DivideDouble:
                    top--;
                    stack[top - 1].Double /= stack[top].Double;
                    break;
                case Op.IntToDouble:
                    stack[top - 1].Double = stack[top - 1].Int;
                    break;

                case Op.Jump:
                    goto jump;
                case Op.JumpIf:
                    if (IsTrue(stack[--top])) goto jump;
                    break;
                case Op.JumpUnless:
                    if (!IsTrue(stack[--top])) goto jump;
                    break;
                case Op.JumpIfCompared:
                case Op.JumpUnlessCompared:
                    top -= 2;
                    Arithmetic.Apply(
                        (int)now.Bits, ref stack[top], stack[top + 1]);
                    if (stack[top].Bool == (now.Op == Op.JumpIfCompared))
                        goto jump;
                    break;
                case Op.JumpIfEqualInt:
                    top -= 2;
                    if (stack[top].Int == stack[top + 1].Int) goto jump;
                    break;
                case Op.JumpUnlessEqualInt:
                    top -= 2;
                    if (stack[top].Int != stack[top + 1].Int) goto jump;
                    break;
                case Op.JumpIfLessInt:
                    top -= 2;
                    if (stack[top].Int < stack[top + 1].Int) goto jump;
                    break;
                case Op.JumpUnlessLessInt:
                    top -= 2;
                    if (stack[top].Int >= stack[top + 1].Int) goto jump;
                    break;
                case Op.JumpIfGreaterInt:
                    top -= 2;
                    if (stack[top].Int > stack[top + 1].Int) goto jump;
                    break;
                case Op.JumpUnlessGreaterInt:
                    top -= 2;
                    if (stack[top].Int <= stack[top + 1].Int) goto jump;
                    break;
                case Op.Switch:
                    var targets = (int[])now.Ref!;
                    uint choice = (uint)stack[--top].Int;
                    if (choice >= targets.Length) break;
                    Spend(next - counted);
                    counted = next = targets[choice];
                    break;

                case Op.Call:
                case Op.CallNative:
                    var called = (ModMethod)now.Ref!;
                    top -= now.A;
                    Invoke(called, top);
                    if (called.Result.Kind != Kind.Void) top++;
                    break;
                case Op.CallVirtual:
                    var slot = (ModMethod)now.Ref!;
                    top -= now.A;
                    Invoke(Dispatch(slot, ref stack[top]), top);
                    if (slot.Result.Kind != Kind.Void) top++;
                    break;
                case Op.CallDelegate:
                    top -= now.A;
                    CallDelegate(top, now.A - 1);
                    if (((ModMethod)now.Ref!).Result.Kind != Kind.Void)
                        top++;
                    break;
                case Op.Return:
                    Spend(next - counted);
                    if (now.A != 0) stack[start] = stack[top - 1];
                    return;
                case Op.Initialize:
                    Statics((ModType)now.Ref!, top);
                    break;

                case Op.New:
                    top -= now.A;
                    stack[top] = New((ModMethod)now.Ref!, top, now.A);
                    top++;
                    break;
                case Op.NewStruct:
                    top -= now.A;
                    stack[top] = NewStruct((ModMethod)now.Ref!, top, now.A);
                    top++;
                    break;
                case Op.NewNative:
                    top -= now.A;
                    free = top + now.A;
                    var constructor = (ModMethod)now.Ref!;
                    stack[top] = constructor.Native!(
                        this, constructor, stack.AsSpan(top, now.A));
                    top++;
                    break;
                case Op.NewDelegate:
                    top--;
                    Charge(4);
                    stack[top - 1] = Value.From(new DelegateInstance(
                        ((ModMethod)now.Ref!).Owner,
                        [(stack[top - 1].Ref, (ModMethod)stack[top].Ref!)]));
                    break;
                case Op.LoadFunction:
                    stack[top++] = Value.From(now.Ref);
                    break;
                case Op.LoadVirtualFunction:
                    stack[top - 1] = Value.From(
                        TypeOf(stack[top - 1].Ref!)
                            .Resolve((ModMethod)now.Ref!));
                    break;

                case Op.Box:
                    stack[top - 1] =
                        Box((ModType)now.Ref!, stack[top - 1]);
                    break;
                case Op.Unbox:
                    stack[top - 1] = Value.Address(
                        Unbox((ModType)now.Ref!, stack[top - 1].Ref), 0);
                    break;
                case Op.UnboxAny:
                    var unboxed = (ModType)now.Ref!;
                    stack[top - 1] = unboxed.Kind == Kind.Struct
                        ? Copy(Unbox(unboxed, stack[top - 1].Ref)[0])
                        : Unbox(unboxed, stack[top - 1].Ref)[0];
                    break;
                case Op.Cast:
                    if (stack[top - 1].Ref is { } cast
                        && !((ModType)now.Ref!).Accepts(TypeOf(cast)))
                        throw new InvalidCastException();
                    break;
                case Op.IsInstance:
                    if (stack[top - 1].Ref is { } tested
                        && !IsInstance((ModType)now.Ref!, tested))
                        stack[top - 1] = default;
                    break;
                case Op.BoxThis:
                    ref Value self = ref stack[top - 1 - now.A];
                    var type = (ModType)now.Ref!;
                    self = Box(type, type.Kind == Kind.Struct
                        ? Copy(self.Target)
                        : self.Target);
                    break;

                case Op.Throw:
                    throw new ModException(
                        (Instance)(stack[top - 1].Ref
                            ?? throw new NullReferenceException()),
                        $"{frame.Method.Owner.Name}.{frame.Method.Name}");
                case Op.Rethrow:
                    throw CaughtAt(frame, frame.Next);
                case Op.Leave:
                    Leave(frame, frame.Next, now.A);
                    top = frame.Top;
                    goto jump;
                case Op.EndFinally:
                    Spend(next - counted);
                    return;
                default:
                    throw new ModStoppedException($"rozkaz {now.Op}");
            }
            continue;

        jump:
            Spend(next - counted);
            counted = next = now.A;
        }
    }

    // Zapis null, inaczej niż zwykłego odwołania, prawie nic nie kosztuje.
    static void PutNumber(ref Value place, long bits)
    {
        place.Bits = bits;
        place.Ref = null;
    }

    static bool IsTrue(in Value value) =>
        value.Ref != null || value.Bits != 0;

    Value[] FieldsAt(int place) => ((Instance)stack[place].Ref!).Fields;

    Value[] ItemsAt(int place) => ((ArrayInstance)stack[place].Ref!).Items;

    /// <summary>
    /// Pola statyczne typu; przy pierwszym użyciu rusza jego konstruktor.
    /// </summary>
    Value[] Statics(ModType type, int top)
    {
        if (statics.TryGetValue(type, out Value[]? fields)) return fields;
        fields = Defaults(type.Statics, 0);
        Charge(fields.Length + 1);
        statics.Add(type, fields);
        if (type.Initializer is { } initializer)
        {
            free = top;
            Call(initializer);
        }
        return fields;
    }

    Value Default(ModType type, int nesting = 0) => type.Kind == Kind.Struct
        ? Value.From(new Instance(type, Defaults(type.Fields, nesting + 1)))
        : default;

    Value[] Defaults(ModField[] fields, int nesting)
    {
        if (nesting > DeepestStruct)
            throw new ModStoppedException("a struct contains itself");
        if (fields.Length == 0) return [];
        var values = new Value[fields.Length];
        for (int i = 0; i < values.Length; i++)
            if (fields[i].Type.Kind == Kind.Struct)
                values[i] = Default(fields[i].Type, nesting);
        return values;
    }

    /// <summary>Kopia struktury razem ze strukturami w środku.</summary>
    static Value Copy(in Value value)
    {
        var source = (Instance)value.Ref!;
        var fields = source.Fields.AsSpan().ToArray();
        if (source.Type.HoldsStructs)
            for (int i = 0; i < fields.Length; i++)
                if (source.Type.Fields[i].Type.Kind == Kind.Struct)
                    fields[i] = Copy(fields[i]);
        return Value.From(new Instance(source.Type, fields));
    }

    // W miejscu, bo ktoś może już mieć adres pola tej struktury.
    static void Overwrite(in Value target, in Value source)
    {
        var to = (Instance)target.Ref!;
        var from = (Instance)source.Ref!;
        if (!to.Type.HoldsStructs)
        {
            from.Fields.CopyTo(to.Fields, 0);
            return;
        }
        ModField[] layout = to.Type.Fields;
        for (int i = 0; i < layout.Length; i++)
            if (layout[i].Type.Kind == Kind.Struct)
                Overwrite(to.Fields[i], from.Fields[i]);
            else
                to.Fields[i] = from.Fields[i];
    }

    void Clear(ref Value target, ModType type)
    {
        if (type.Kind == Kind.Struct) Overwrite(target, Default(type));
        else target = default;
    }

    /// <summary>Nowa tablica wypełniona zerami.</summary>
    public ArrayInstance NewArray(ModType type, long length)
    {
        if (length < 0) throw new OverflowException();
        ModType element = type.Element!;
        bool isStruct = element.Kind == Kind.Struct;
        Charge(4 + length * (isStruct ? 1 + element.Fields.Length : 1));
        var items = new Value[length];
        if (isStruct)
            for (int i = 0; i < items.Length; i++) items[i] = Default(element);
        return new(type, items);
    }

    Value New(ModMethod constructor, int top, int count)
    {
        ModType type = constructor.Owner;
        if (type.IsAbstract)
            throw new ModStoppedException($"{type} is abstract");
        Charge(4 + type.Fields.Length);
        var created = Value.From(
            new Instance(type, Defaults(type.Fields, 0)));
        MakeRoom(top, count) = created;
        Invoke(constructor, top);
        return created;
    }

    Value NewStruct(ModMethod constructor, int top, int count)
    {
        Value[] holder = [Default(constructor.Owner)];
        MakeRoom(top, count) = Value.Address(holder, 0);
        Invoke(constructor, top);
        return holder[0];
    }

    // Miejsce na "this" przed parametrami.
    ref Value MakeRoom(int top, int count)
    {
        Array.Copy(stack, top, stack, top + 1, count);
        return ref stack[top];
    }

    ModMethod Dispatch(ModMethod called, ref Value self)
    {
        object target = self.Ref ?? throw new NullReferenceException();
        ModType type = TypeOf(target);
        if (target is ArrayInstance && called.Owner.IsInterface)
        {
            type = program.ViewOf(type);
            self = Value.From(new Instance(type, [self]));
        }
        ModMethod found = type.Resolve(called);
        // Metoda struktury chce adresu, a metoda object całego pudełka.
        if (target is Instance { Type.IsValue: true } box
            && found.Owner == type)
            self = Value.Address(box.Fields, 0);
        return found;
    }

    void CallDelegate(int top, int count)
    {
        var called = (DelegateInstance)(stack[top].Ref
            ?? throw new NullReferenceException());
        // Każde wywołanie z listy psuje parametry, więc potrzebna kopia.
        Value[] arguments = called.Calls.Length > 1
            ? stack.AsSpan(top + 1, count).ToArray()
            : [];
        for (int i = 0; i < called.Calls.Length; i++)
        {
            if (i > 0) arguments.CopyTo(stack.AsSpan(top + 1));
            (object? target, ModMethod method) = called.Calls[i];
            bool hasTarget = method.Slots > count;
            if (hasTarget)
            {
                stack[top] = Value.From(target);
                if (target is Instance { Type.IsValue: true } box
                    && method.Owner == box.Type)
                    stack[top] = Value.Address(box.Fields, 0);
            }
            else
            {
                Array.Copy(stack, top + 1, stack, top, count);
            }
            Invoke(method, top);
        }
    }

    /// <summary>Typ dowolnego obiektu na stercie moda.</summary>
    public ModType TypeOf(object value) => value switch
    {
        Instance instance          => instance.Type,
        ArrayInstance array        => array.Type,
        DelegateInstance @delegate => @delegate.Type,
        string                     => program.Named("System.String"),
        ModType                    => program.Named("System.Type"),
        _ => throw new InvalidCastException(),
    };

    static bool IsNullable(ModType type) => type.Name == "System.Nullable`1";

    bool IsInstance(ModType wanted, object value) =>
        (IsNullable(wanted) ? wanted.Arguments[0] : wanted)
            .Accepts(TypeOf(value));

    /// <summary>Pakuje wartość; Nullable bez wartości to null.</summary>
    public Value Box(ModType type, Value value)
    {
        if (IsNullable(type))
        {
            Value[] fields = ((Instance)value.Ref!).Fields;
            return fields[0].Bool
                ? Box(type.Arguments[0], fields[1])
                : default;
        }
        Charge(5 + (type.Kind == Kind.Struct ? type.Fields.Length : 0));
        return Value.From(new Instance(type, [value]));
    }

    Value[] Unbox(ModType type, object? boxed)
    {
        if (IsNullable(type))
        {
            Value empty = Default(type);
            Value[] fields = ((Instance)empty.Ref!).Fields;
            if (boxed != null)
            {
                fields[1] = Unbox(type.Arguments[0], boxed)[0];
                fields[0] = Value.From(true);
            }
            return [empty];
        }
        if (boxed == null) throw new NullReferenceException();
        // Wyliczenie i jego liczbę można rozpakować zamiennie.
        return boxed is Instance instance && (instance.Type == type
                || instance.Type.Kind == type.Kind && type.Kind != Kind.Struct
                    && instance.Type.IsValue)
            ? instance.Fields
            : throw new InvalidCastException();
    }
}
