using System.Reflection;
using System.Reflection.Metadata;

namespace Kosmos.Modding;

/// <summary>
/// Kod jednego moda razem z biblioteką FreeOrbit.Api. Nie ma w nim stanu
/// gry, więc jeden program służy wszystkim światom; stan ma
/// <see cref="Machine"/>.
/// </summary>
sealed class ModProgram
{
    // Zasób nosi nazwę projektu; sam plik to FreeOrbit.Api.dll.
    const string Library = "Kosmos.Mods.dll";

    // Mod, który tworzy bez końca nowe typy, i tak zostanie zatrzymany.
    const int MostTypes = 20_000;

    static readonly Lazy<byte[]> LibraryImage = new(() =>
    {
        using Stream stream =
            typeof(ModProgram).Assembly.GetManifestResourceStream(Library)!;
        var image = new byte[stream.Length];
        stream.ReadExactly(image);
        return image;
    });

    static readonly Dictionary<string, Kind> BuiltIn = new()
    {
        ["Void"]    = Kind.Void,
        ["Boolean"] = Kind.Bool,
        ["Char"]    = Kind.Char,
        ["SByte"]   = Kind.SByte,
        ["Byte"]    = Kind.Byte,
        ["Int16"]   = Kind.Short,
        ["UInt16"]  = Kind.UShort,
        ["Int32"]   = Kind.Int,
        ["UInt32"]  = Kind.UInt,
        ["Int64"]   = Kind.Long,
        ["UInt64"]  = Kind.ULong,
        ["IntPtr"]  = Kind.Long,
        ["UIntPtr"] = Kind.ULong,
        ["Single"]  = Kind.Float,
        ["Double"]  = Kind.Double,
        ["Object"]             = Kind.Ref,
        ["String"]             = Kind.Ref,
        ["ValueType"]          = Kind.Ref,
        ["Enum"]               = Kind.Ref,
        ["Array"]              = Kind.Ref,
        ["Delegate"]           = Kind.Ref,
        ["MulticastDelegate"]  = Kind.Ref,
        ["Attribute"]          = Kind.Ref,
        ["RuntimeFieldHandle"] = Kind.Ref,
        ["RuntimeTypeHandle"]  = Kind.Ref,

        // Są w podpisie każdego delegata, choć nikt ich nie używa.
        ["IAsyncResult"]       = Kind.Ref,
        ["AsyncCallback"]      = Kind.Ref,

        // Tak kompilator oznacza "init" i "in".
        ["Runtime.CompilerServices.IsExternalInit"] = Kind.Ref,
        ["Runtime.InteropServices.InAttribute"]     = Kind.Ref,
    };

    readonly List<ModModule> modules = [];
    readonly Dictionary<string, ModType> types = [];
    readonly Dictionary<string, ModMethod> methods = [];
    readonly Dictionary<string, (ModModule, TypeDefinitionHandle)> named =
        [];

    /// <summary>Wczytuje mod i sprawdza, czy da się go wykonać.</summary>
    /// <param name="name">Nazwa moda do komunikatów.</param>
    /// <param name="images">Treść jego plików DLL.</param>
    /// <exception cref="InvalidDataException">
    /// Plik jest zepsuty albo używa czegoś, czego gra nie obsługuje.
    /// </exception>
    public ModProgram(string name, IEnumerable<byte[]> images)
    {
        Name = name;
        try
        {
            Add(LibraryImage.Value);
            foreach (byte[] image in images) Add(image);
            Object = Named("System.Object");
            Entries = FindEntries();
        }
        catch (Exception e) when (e is UnsupportedException
            or ModStoppedException)
        {
            throw new InvalidDataException(e.Message, e);
        }
        catch (Exception e) when (e is BadImageFormatException
            or ArgumentException or InvalidCastException
            or IndexOutOfRangeException or InvalidOperationException)
        {
            throw new InvalidDataException($"zepsuty DLL: {e.Message}", e);
        }
    }

    public string Name { get; }

    /// <summary>Klasy, które dziedziczą z Mod.</summary>
    public ModType[] Entries { get; }

    public ModType Object { get; }

    /// <summary>object.ToString i jego towarzysze, do wołania z gry.
    /// </summary>
    public ModMethod ToStringMethod => OnObject("ToString", "String");
    public ModMethod EqualsMethod => OnObject("Equals", "Boolean", Object);
    public ModMethod HashMethod => OnObject("GetHashCode", "Int32");

    ModMethod OnObject(
        string name, string result, params ModType[] parameters) =>
        BuiltInMethod(
            Object, name, [], parameters, Named($"System.{result}"),
            MethodAttributes.Virtual,
            Natives.Find(Object.Name, name, parameters.Length)!);

    void Add(byte[] image)
    {
        var module = new ModModule(this, image);
        modules.Add(module);
        foreach (TypeDefinitionHandle type in module.Reader.TypeDefinitions)
            named.TryAdd(module.NameOf(type), (module, type));
    }

    ModType[] FindEntries()
    {
        ModType[] all = [.. modules.Skip(1).SelectMany(TypesOf)];
        foreach (ModType type in all) Check(type);
        ModType mod = Named("FreeOrbit.Mod");
        ModType[] entries =
        [
            .. all.Where(type => !type.IsAbstract
                && type.Arguments.Length == 0 && mod.Accepts(type)),
        ];
        return entries.Length > 0
            ? entries
            : throw new InvalidDataException(
                "code/ has no class derived from FreeOrbit.Mod");
    }

    IEnumerable<ModType> TypesOf(ModModule module) => module.Reader
        .TypeDefinitions.Select(type => Type(module, type, []));

    /// <summary>
    /// Sprawdza całą bibliotekę dla modów; dla testów, bo mody i tak
    /// używają tylko jej części.
    /// </summary>
    public void CheckLibrary()
    {
        foreach (ModType type in TypesOf(modules[0])) Check(type);
    }

    // Tłumaczy każdą metodę zawczasu, żeby brak wyszedł przy starcie gry,
    // a nie w połowie lotu.
    static void Check(ModType type)
    {
        // Atrybutów nikt nie wykonuje, a listy dopisane przez kompilator
        // mają metody, których prawie nikt nie woła.
        if (type.Base?.Name == "System.Attribute" || type.IsDelegate
            || type.Name.StartsWith("<>z__")) return;
        foreach (ModMethod method in type.AllMethods)
            if (!method.IsAbstract && method.Native == null) _ = method.Code;
    }

    /// <summary>Typ o pełnej nazwie z .NET, z biblioteki albo moda.</summary>
    public ModType Named(string name)
    {
        if (types.TryGetValue(name, out ModType? known)) return known;
        if (named.TryGetValue(name, out var place))
            return Type(place.Item1, place.Item2, []);
        string shortName = name.StartsWith("System.") ? name[7..] : "";
        if (!BuiltIn.ContainsKey(shortName) && !Natives.Knows(name))
            throw new UnsupportedException(name);
        return Remember(name, new(this, null, default, name, [])
        {
            Kind   = BuiltIn.GetValueOrDefault(shortName, Kind.Ref),
            Number = types.Count,
        });
    }

    ModType Remember(string key, ModType type) => types.Count < MostTypes
        ? types[key] = type
        : throw new ModStoppedException("the mod has too many types");

    /// <summary>Typ z pliku z podstawionymi parametrami.</summary>
    public ModType Type(
        ModModule module, TypeDefinitionHandle handle, ModType[] arguments)
    {
        string key = $"{modules.IndexOf(module)}:{handle.GetHashCode()}"
            + Numbers(arguments);
        if (types.TryGetValue(key, out ModType? known)) return known;
        TypeDefinition definition = module.Reader.GetTypeDefinition(handle);
        string name = module.NameOf(handle);
        string parent = definition.BaseType.Kind == HandleKind.TypeReference
            ? module.NameOf((TypeReferenceHandle)definition.BaseType)
            : "";
        // System.Enum też dziedziczy po ValueType, ale sam jest klasą.
        bool isEnum = parent == "System.Enum";
        Kind kind = isEnum
            ? EnumKind(module, definition)
            : parent == "System.ValueType" ? Kind.Struct : Kind.Ref;
        return Remember(key, new(this, module, handle, name, arguments)
        {
            Kind   = kind,
            IsEnum = isEnum,
            Number = types.Count,
        });
    }

    static Kind EnumKind(ModModule module, TypeDefinition definition) =>
        definition.GetFields()
            .Select(module.Reader.GetFieldDefinition)
            .First(field => !field.Attributes.HasFlag(FieldAttributes.Static))
            .DecodeSignature(module, new([], [])).Kind;

    static string Numbers(ModType[] arguments) => arguments.Length == 0
        ? ""
        : $"<{string.Join(',', arguments.Select(type => type.Number))}>";

    public ModType ArrayOf(ModType element) => Made(element, "[]", Kind.Ref);

    public ModType AddressOf(ModType element) =>
        Made(element, "&", Kind.Address);

    ModType Made(ModType element, string suffix, Kind kind)
    {
        string key = $"{element.Number}{suffix}";
        return types.TryGetValue(key, out ModType? known)
            ? known
            : Remember(key, new(this, null, default, element + suffix, [])
            {
                Kind    = kind,
                Element = element,
                Number  = types.Count,
            });
    }

    /// <summary>Klasa, przez którą tablica udaje listę.</summary>
    public ModType ViewOf(ModType array)
    {
        var (module, handle) =
            named["System.Collections.Generic.ArrayView`1"];
        return Type(module, handle, [array.Element!]);
    }

    /// <summary>Metoda z pliku z podstawionymi parametrami.</summary>
    public ModMethod Method(
        ModType owner, MethodDefinitionHandle handle, ModType[] arguments)
    {
        string key = $"{owner.Number}:{handle.GetHashCode()}"
            + Numbers(arguments);
        if (methods.TryGetValue(key, out ModMethod? known)) return known;
        ModModule module = owner.Module!;
        MethodDefinition definition =
            module.Reader.GetMethodDefinition(handle);
        MethodSignature<ModType> signature = definition.DecodeSignature(
            module, new(owner.Arguments, arguments));
        string name = module.Reader.GetString(definition.Name);
        bool hollow = definition.RelativeVirtualAddress == 0
            && !definition.Attributes.HasFlag(MethodAttributes.Abstract)
            && !owner.IsDelegate;
        Native? native = hollow || owner.Name == Natives.CompilerHelpers
            ? Natives.Find(owner.Name, name, signature.ParameterTypes.Length)
            : null;
        if (hollow && native == null)
            throw new UnsupportedException($"{owner}.{name}");
        return methods[key] = new(
            owner, handle, name, arguments, [.. signature.ParameterTypes],
            signature.ReturnType, definition.Attributes)
        {
            Native = native,
        };
    }

    /// <summary>Szuka metody, do której odwołuje się inny plik.</summary>
    public ModMethod Find(
        ModType owner,
        string name,
        MethodSignature<ModType> signature,
        ModType[] arguments)
    {
        ModType[] parameters = [.. signature.ParameterTypes];
        for (ModType? type = owner; type != null; type = type.Base)
        {
            ModMethod? found = InFile(type, name, parameters, arguments)
                ?? InStringMethods(type, name, signature, arguments)
                ?? BuiltInMethod(type, name, signature, arguments);
            if (found != null) return found;
        }
        // Interfejs nie dziedziczy po object, ale jego metody ma.
        if (owner.IsInterface)
            return Find(Object, name, signature, arguments);
        throw new UnsupportedException(
            $"{owner}.{name}({string.Join(", ", (object[])parameters)})");
    }

    static ModMethod? InFile(
        ModType type, string name, ModType[] parameters, ModType[] arguments)
        => type.Methods(name)
            .Select(method => method.With(arguments))
            .FirstOrDefault(method => method != null
                && method.Parameters.SequenceEqual(parameters));

    ModMethod? InStringMethods(
        ModType type,
        string name,
        MethodSignature<ModType> signature,
        ModType[] arguments)
    {
        if (type.Name != "System.String") return null;
        ModType[] parameters = signature.Header.IsInstance
            ? [type, .. signature.ParameterTypes]
            : [.. signature.ParameterTypes];
        return InFile(
            Named("System.StringMethods"), name, parameters, arguments);
    }

    ModMethod? BuiltInMethod(
        ModType type,
        string name,
        MethodSignature<ModType> signature,
        ModType[] arguments)
    {
        int count = signature.ParameterTypes.Length;
        Native? native = Natives.Find(type.Name, name, count)
            ?? (type.Module == null && type.IsValue || type.IsEnum
                ? Natives.Find("*", name, count)
                : null);
        if (native == null) return null;
        var attributes = signature.Header.IsInstance ? 0
            : MethodAttributes.Static;
        if (type == Object && name is "ToString" or "Equals" or "GetHashCode"
            && signature.Header.IsInstance)
            attributes |= MethodAttributes.Virtual;
        return BuiltInMethod(
            type, name, arguments, [.. signature.ParameterTypes],
            signature.ReturnType, attributes, native);
    }

    ModMethod BuiltInMethod(
        ModType type,
        string name,
        ModType[] arguments,
        ModType[] parameters,
        ModType result,
        MethodAttributes attributes,
        Native native)
    {
        string key = $"{type.Number}.{name}{Numbers(arguments)}"
            + $"({Numbers(parameters)}){attributes}";
        if (methods.TryGetValue(key, out ModMethod? known)) return known;
        return methods[key] = new(
            type, default, name, arguments, parameters, result, attributes)
        {
            Native = native,
        };
    }

    /// <summary>
    /// Metoda interfejsu na liczbie albo tekście, na przykład
    /// IComparable&lt;int&gt;.CompareTo; null, gdy jej nie ma.
    /// </summary>
    public ModMethod? OnBuiltIn(ModType type, ModMethod called)
    {
        if (type.Module != null && !type.IsEnum) return null;
        int count = called.Parameters.Length;
        Native? native = Natives.Find(type.Name, called.Name, count)
            ?? (type.IsValue
                ? Natives.Find("*", called.Name, count)
                : null);
        return native == null
            ? null
            : BuiltInMethod(
                type, called.Name, called.Arguments, called.Parameters,
                called.Result, 0, native);
    }

    /// <summary>Numer pliku do zapisu gry.</summary>
    public int NumberOf(ModModule module) => modules.IndexOf(module);

    /// <summary>Typ z zapisu gry.</summary>
    /// <exception cref="InvalidDataException">Nie ma takiego.</exception>
    public ModType Type(int module, int row, ModType[] arguments)
    {
        if (module < 0 || module >= modules.Count || row < 1
            || row > modules[module].Reader.TypeDefinitions.Count)
            throw new InvalidDataException("the save has an unknown mod type");
        TypeDefinitionHandle handle =
            System.Reflection.Metadata.Ecma335.MetadataTokens
                .TypeDefinitionHandle(row);
        return modules[module].Reader.GetTypeDefinition(handle)
            .GetGenericParameters().Count == arguments.Length
            ? Type(modules[module], handle, arguments)
            : throw new InvalidDataException("the save has a bad mod type");
    }
}
