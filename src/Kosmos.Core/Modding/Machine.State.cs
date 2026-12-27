using System.Reflection.Metadata.Ecma335;

namespace Kosmos.Modding;

// Stan moda w zapisie gry i w migawkach dla graczy: wszystko, do czego da się
// dojść z jego pól. Obiekt opisany jest raz, przy pierwszym użyciu, a jego
// treść idzie dalej, w kolejności znajdowania. Dzięki temu długa lista
// połączonych obiektów nie wymaga głębokiej rekurencji.
sealed partial class Machine
{
    /// <summary>Największy zapis jednego moda, bajty.</summary>
    public const int LargestState = 64 * 1024;

    // Rozmiar sprawdzamy co tyle taktów, a po większych zakupach od razu.
    const int CheckPeriod = 10, ManyValues = 1000;

    enum Tag : byte
    {
        Null,
        Known,
        Instance,
        Array,
        Text,
        Delegate,
    }

    readonly List<Instance> entries = [];
    bool started;

    /// <summary>Dlaczego mod został wyłączony; null = działa.</summary>
    public string? Failure { get; private set; }

    /// <summary>Jeden takt moda. Błąd wyłącza go na stałe.</summary>
    public void Tick()
    {
        if (Failure != null) return;
        Refill();
        try
        {
            if (!started) Start();
            foreach (Instance entry in entries) CallEntry(entry, "Tick");
            CheckSize();
        }
        catch (ModException e)
        {
            Stop($"{e.Error.Type.Name} w {e.Place}: {MessageOf(e.Error)}");
        }
        catch (Exception e) when (e is ModStoppedException
            or UnsupportedException or InvalidDataException)
        {
            Stop(e.Message);
        }
    }

    // Stan zepsutego moda nikomu nie jest już potrzebny.
    void Stop(string reason)
    {
        Failure = $"Mod {program.Name} switched off: {reason}";
        entries.Clear();
        statics.Clear();
    }

    string MessageOf(Instance error)
    {
        try
        {
            Refill();
            return Text(error);
        }
        catch (Exception e) when (e is ModException
            or ModStoppedException or UnsupportedException)
        {
            return "?";
        }
    }

    void Start()
    {
        started = true;
        foreach (ModType type in program.Entries)
        {
            var created = new Instance(type, Defaults(type.Fields, 0));
            Statics(type, 0);
            ModMethod constructor = type.Methods(".ctor")
                .FirstOrDefault(method => method.Parameters.Length == 0)
                ?? throw new InvalidDataException(
                    $"{type} needs a constructor without parameters");
            Call(constructor, Value.From(created));
            entries.Add(created);
        }
        foreach (Instance entry in entries) CallEntry(entry, "Start");
    }

    void CallEntry(Instance entry, string name)
    {
        Value self = Value.From(entry);
        ModMethod slot = program.Named("FreeOrbit.Mod").Methods(name)[0];
        Call(Dispatch(slot, ref self), self);
    }

    // Kiedy mierzyć, zależy tylko od taktu i jego przebiegu, a nie od tego,
    // co było wcześniej. Dzięki temu każdy gracz wyłączy mod w tym samym
    // takcie, także ten, kto dołączył później.
    void CheckSize()
    {
        bool isDue = world.Ticks % CheckPeriod == 0
            || allocated > ManyValues;
        if (isDue && Packed().Length > LargestState)
            throw new ModStoppedException("the mod remembers too much");
    }

    byte[] Packed()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        new Saver(program, writer).Save(entries, statics);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Zapisuje cały stan moda.</summary>
    public void Write(BinaryWriter writer)
    {
        byte[] state = [];
        try
        {
            if (Failure == null) state = Packed();
        }
        catch (ModStoppedException e)
        {
            // Takiego stanu nikt by nie odtworzył, a zapis gry ma się udać.
            Stop(e.Message);
        }
        writer.Write(Failure ?? "");
        if (Failure != null) return;
        writer.Write(started);
        writer.Write(state);
    }

    /// <summary>Odtwarza stan zapisany przez <see cref="Write"/>.</summary>
    /// <exception cref="InvalidDataException">Dane są zepsute.</exception>
    public void Read(BinaryReader reader)
    {
        string failure = reader.ReadString();
        if (failure != "")
        {
            Failure = failure;
            return;
        }
        started = reader.ReadBoolean();
        Refill();
        new Loader(this, reader).Load();
        if (started && !entries.Select(entry => entry.Type)
            .SequenceEqual(program.Entries))
            throw new InvalidDataException("the save has a bad mod state");
    }

    sealed class Saver(ModProgram program, BinaryWriter writer)
    {
        readonly Dictionary<object, int> known =
            new(ReferenceEqualityComparer.Instance);
        readonly Dictionary<string, int> texts = [];
        readonly Dictionary<ModType, int> types = [];
        readonly Queue<object> waiting = new();
        int count;

        public void Save(
            List<Instance> entries, Dictionary<ModType, Value[]> statics)
        {
            writer.Write7BitEncodedInt(entries.Count);
            foreach (Instance entry in entries) WriteReference(entry);
            writer.Write7BitEncodedInt(statics.Count);
            foreach (var (type, fields) in statics)
            {
                WriteType(type);
                WriteFields(type.Statics, fields);
            }
            while (waiting.TryDequeue(out object? next)) WriteContent(next);
        }

        void WriteFields(ModField[] layout, Value[] fields)
        {
            for (int i = 0; i < layout.Length; i++)
                Write(layout[i].Type, fields[i]);
        }

        void Write(ModType type, in Value value)
        {
            switch (type.Kind)
            {
                case Kind.Ref:
                    WriteReference(value.Ref);
                    break;
                case Kind.Struct:
                    WriteFields(type.Fields, ((Instance)value.Ref!).Fields);
                    break;
                case Kind.Double or Kind.Float:
                    writer.Write(value.Bits);
                    break;
                default:
                    writer.Write7BitEncodedInt64(value.Bits);
                    break;
            }
        }

        void WriteReference(object? value)
        {
            int number = 0;
            // Tekst poznajemy po treści: czy dwa takie same to jeden obiekt,
            // zależy od .NET, a zapis ma być u każdego taki sam.
            bool isKnown = value is string text
                ? texts.TryGetValue(text, out number)
                : value != null && known.TryGetValue(value, out number);
            if (value == null || isKnown)
            {
                writer.Write((byte)(value == null ? Tag.Null : Tag.Known));
                if (value != null) writer.Write7BitEncodedInt(number);
                return;
            }
            if (value is string fresh) texts.Add(fresh, count++);
            else known.Add(value, count++);
            WriteHeader(value);
        }

        void WriteHeader(object value)
        {
            switch (value)
            {
                case string text:
                    writer.Write((byte)Tag.Text);
                    // Nie UTF-8, bo mod może mieć pół znaku zastępczego.
                    writer.Write7BitEncodedInt(text.Length);
                    foreach (char letter in text)
                        writer.Write7BitEncodedInt(letter);
                    return;
                case Instance instance:
                    writer.Write((byte)Tag.Instance);
                    WriteType(instance.Type);
                    break;
                case ArrayInstance array:
                    writer.Write((byte)Tag.Array);
                    WriteType(array.Type);
                    writer.Write7BitEncodedInt(array.Items.Length);
                    break;
                case DelegateInstance made:
                    writer.Write((byte)Tag.Delegate);
                    WriteType(made.Type);
                    writer.Write7BitEncodedInt(made.Calls.Length);
                    break;
                default:
                    throw new ModStoppedException(
                        $"cannot save {value.GetType().Name}");
            }
            waiting.Enqueue(value);
        }

        void WriteContent(object value)
        {
            switch (value)
            {
                case Instance { Type.IsValue: true } box:
                    Write(box.Type, box.Fields[0]);
                    break;
                case Instance instance:
                    WriteFields(instance.Type.Fields, instance.Fields);
                    break;
                case ArrayInstance array:
                    foreach (Value item in array.Items)
                        Write(array.Type.Element!, item);
                    break;
                case DelegateInstance made:
                    foreach (var (target, method) in made.Calls)
                    {
                        WriteReference(target);
                        WriteMethod(method);
                    }
                    break;
            }
        }

        void WriteMethod(ModMethod method)
        {
            if (method.Handle.IsNil)
                throw new ModStoppedException(
                    $"cannot save a delegate to {method}; use a lambda");
            WriteType(method.Owner);
            writer.Write7BitEncodedInt(
                MetadataTokens.GetRowNumber(method.Handle));
            WriteTypes(method.Arguments);
        }

        void WriteTypes(ModType[] list)
        {
            writer.Write7BitEncodedInt(list.Length);
            foreach (ModType type in list) WriteType(type);
        }

        // 0 = nowy typ z opisem, n = n-ty już opisany.
        void WriteType(ModType type)
        {
            if (types.TryGetValue(type, out int number))
            {
                writer.Write7BitEncodedInt(number);
                return;
            }
            writer.Write7BitEncodedInt(0);
            if (type.IsArray)
            {
                writer.Write((byte)TypeForm.Array);
                WriteType(type.Element!);
            }
            else if (type.Module == null)
            {
                writer.Write((byte)TypeForm.BuiltIn);
                writer.Write(type.Name);
            }
            else
            {
                writer.Write((byte)TypeForm.Defined);
                writer.Write7BitEncodedInt(program.NumberOf(type.Module));
                writer.Write7BitEncodedInt(
                    MetadataTokens.GetRowNumber(type.Handle));
                WriteTypes(type.Arguments);
            }
            types.Add(type, types.Count + 1);
        }
    }

    enum TypeForm : byte
    {
        BuiltIn,
        Array,
        Defined,
    }

    // Dane mogą przyjść z sieci, więc każdy typ i rozmiar jest sprawdzany.
    sealed class Loader(Machine machine, BinaryReader reader)
    {
        const int DeepestType = 20;

        readonly ModProgram program = machine.Program;
        readonly List<object> known = [];
        readonly List<ModType> types = [];
        readonly Queue<object> waiting = new();

        static InvalidDataException Broken =>
        new("the save has a bad mod state");

        int ReadCount(int most = LargestState)
        {
            int count = reader.Read7BitEncodedInt();
            return count >= 0 && count <= most ? count : throw Broken;
        }

        public void Load()
        {
            int entries = ReadCount();
            for (int i = 0; i < entries; i++)
                machine.entries.Add(
                    ReadReference(program.Object) as Instance
                        ?? throw Broken);
            int statics = ReadCount();
            for (int i = 0; i < statics; i++)
            {
                ModType type = ReadType();
                Value[] fields = machine.Defaults(type.Statics, 0);
                ReadFields(type.Statics, fields);
                if (!machine.statics.TryAdd(type, fields)) throw Broken;
            }
            while (waiting.TryDequeue(out object? next)) ReadContent(next);
        }

        void ReadFields(ModField[] layout, Value[] fields)
        {
            for (int i = 0; i < layout.Length; i++)
                fields[i] = Read(layout[i].Type);
        }

        Value Read(ModType type)
        {
            switch (type.Kind)
            {
                case Kind.Ref:
                    return Value.From(ReadReference(type));
                case Kind.Struct:
                    Value made = machine.Default(type);
                    ReadFields(type.Fields, ((Instance)made.Ref!).Fields);
                    return made;
                case Kind.Double or Kind.Float:
                    return Value.From(reader.ReadInt64());
                default:
                    return Value.From(reader.Read7BitEncodedInt64());
            }
        }

        object? ReadReference(ModType wanted)
        {
            var tag = (Tag)reader.ReadByte();
            if (tag == Tag.Null) return null;
            object value;
            if (tag == Tag.Known)
            {
                value = known[ReadCount(known.Count - 1)];
            }
            else
            {
                value = ReadHeader(tag);
                known.Add(value);
                if (value is not string) waiting.Enqueue(value);
            }
            return wanted.Accepts(machine.TypeOf(value))
                ? value
                : throw Broken;
        }

        object ReadHeader(Tag tag)
        {
            if (tag == Tag.Text)
            {
                var letters = new char[ReadCount()];
                machine.Charge(letters.Length);
                for (int i = 0; i < letters.Length; i++)
                    letters[i] = (char)ReadCount(char.MaxValue);
                return new string(letters);
            }
            ModType type = ReadType();
            switch (tag)
            {
                case Tag.Instance when type.Module != null && !type.IsDelegate
                    && !type.IsAbstract || type.IsValue:
                    machine.Charge(4 + type.Fields.Length);
                    return new Instance(type, type.IsValue
                        ? [machine.Default(type)]
                        : machine.Defaults(type.Fields, 0));
                case Tag.Array when type.IsArray:
                    return machine.NewArray(type, ReadCount());
                case Tag.Delegate when type.IsDelegate:
                    int calls = ReadCount();
                    machine.Charge(4 + 2 * calls);
                    return new DelegateInstance(
                        type, new (object?, ModMethod)[calls]);
                default:
                    throw Broken;
            }
        }

        void ReadContent(object value)
        {
            switch (value)
            {
                case Instance { Type.IsValue: true } box:
                    box.Fields[0] = Read(box.Type);
                    break;
                case Instance instance:
                    ReadFields(instance.Type.Fields, instance.Fields);
                    break;
                case ArrayInstance array:
                    for (int i = 0; i < array.Items.Length; i++)
                        array.Items[i] = Read(array.Type.Element!);
                    break;
                case DelegateInstance made:
                    ModType[] parameters =
                        made.Type.Methods("Invoke")[0].Parameters;
                    for (int i = 0; i < made.Calls.Length; i++)
                        made.Calls[i] = ReadCall(parameters.Length);
                    break;
            }
        }

        (object?, ModMethod) ReadCall(int parameters)
        {
            object? target = ReadReference(program.Object);
            ModType owner = ReadType();
            int row = reader.Read7BitEncodedInt();
            ModType[] arguments = ReadTypes();
            ModMethod method = owner.AllMethods.FirstOrDefault(method =>
                    MetadataTokens.GetRowNumber(method.Handle) == row)
                ?.With(arguments) ?? throw Broken;
            bool fits = method.Slots == parameters
                || method.Slots == parameters + 1;
            return fits && !method.IsAbstract
                ? (target, method)
                : throw Broken;
        }

        ModType[] ReadTypes(int nesting = 0)
        {
            var list = new ModType[ReadCount(16)];
            for (int i = 0; i < list.Length; i++) list[i] = ReadType(nesting);
            return list;
        }

        ModType ReadType(int nesting = 0)
        {
            if (nesting > DeepestType) throw Broken;
            int number = ReadCount(types.Count);
            if (number > 0) return types[number - 1];
            ModType type = (TypeForm)reader.ReadByte() switch
            {
                TypeForm.BuiltIn => program.Named(reader.ReadString()),
                TypeForm.Array => program.ArrayOf(ReadType(nesting + 1)),
                TypeForm.Defined => program.Type(
                    ReadCount(), ReadCount(int.MaxValue),
                    ReadTypes(nesting + 1)),
                _ => throw Broken,
            };
            types.Add(type);
            return type;
        }
    }
}
