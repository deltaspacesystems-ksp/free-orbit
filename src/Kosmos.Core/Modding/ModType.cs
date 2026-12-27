using System.Reflection;
using System.Reflection.Metadata;

namespace Kosmos.Modding;

/// <summary>Jak wartość leży w pamięci interpretera.</summary>
enum Kind : byte
{
    Void,
    Bool,
    Char,
    SByte,
    Byte,
    Short,
    UShort,
    Int,
    UInt,
    Long,
    ULong,
    Float,
    Double,
    Ref,
    Struct,
    Address,
}

/// <summary>Pole klasy albo struktury.</summary>
sealed record ModField(
    ModType Owner,
    FieldDefinitionHandle Handle,
    string Name,
    ModType Type,
    int Index,
    bool IsStatic);

/// <summary>
/// Typ widziany przez mody, już z podstawionymi parametrami: List&lt;int&gt;
/// i List&lt;string&gt; to dwa różne typy. Ten sam typ to zawsze ten sam
/// obiekt.
/// </summary>
sealed class ModType(
    ModProgram program,
    ModModule? module,
    TypeDefinitionHandle handle,
    string name,
    ModType[] arguments)
{
    Members? members;
    readonly Dictionary<ModMethod, ModMethod> overrides = [];

    sealed record Members(
        ModType? Base,
        ModType[] Interfaces,
        ModField[] Fields,
        ModField[] Statics,
        Dictionary<string, ModMethod[]> Methods)
    {
        public readonly bool HoldsStructs =
            Fields.Any(field => field.Type.Kind == Kind.Struct);
    }

    public readonly ModProgram Program = program;
    public readonly ModModule? Module = module;
    public readonly TypeDefinitionHandle Handle = handle;
    public readonly ModType[] Arguments = arguments;

    /// <summary>
    /// Nazwa jak w .NET, bez parametrów: "System.Int32",
    /// "System.Collections.Generic.List`1".
    /// </summary>
    public readonly string Name = name;

    public Kind Kind { get; init; } = Kind.Ref;

    /// <summary>Typ elementu tablicy albo tego, na co wskazuje adres.</summary>
    public ModType? Element { get; init; }

    /// <summary>Kolejny numer, tylko do kluczy w słownikach.</summary>
    public int Number { get; init; }

    public bool IsEnum { get; init; }
    public bool IsArray => Element != null && Kind == Kind.Ref;
    public bool IsValue => Kind is not (Kind.Ref or Kind.Address);

    // Po nazwie bazy, bo pytanie pada już w trakcie wczytywania typu.
    public bool IsDelegate { get; } = module?.Reader
        .GetTypeDefinition(handle).BaseType
            is { Kind: HandleKind.TypeReference } parent
        && module.NameOf((TypeReferenceHandle)parent)
            == "System.MulticastDelegate";

    TypeDefinition Definition => Module!.Reader.GetTypeDefinition(Handle);

    public bool IsInterface => Module != null
        && Definition.Attributes.HasFlag(TypeAttributes.Interface);
    public bool IsAbstract => Module != null
        && Definition.Attributes.HasFlag(TypeAttributes.Abstract);

    // Leniwie, bo klasa może mieć pole własnego typu.
    Members Content => members ??= Load();

    public ModType? Base => Content.Base;
    public ModType[] Interfaces => Content.Interfaces;

    /// <summary>Pola obiektu, najpierw odziedziczone.</summary>
    public ModField[] Fields => Content.Fields;

    public ModField[] Statics => Content.Statics;

    /// <summary>Czy jakieś pole jest strukturą.</summary>
    public bool HoldsStructs => Content.HoldsStructs;

    /// <summary>Konstruktor statyczny albo null.</summary>
    public ModMethod? Initializer =>
        Methods(".cctor") is [var initializer] ? initializer : null;

    /// <summary>Metody tego typu o tej nazwie, bez odziedziczonych.</summary>
    public ModMethod[] Methods(string method) =>
        Content.Methods.GetValueOrDefault(method, []);

    public IEnumerable<ModMethod> AllMethods =>
        Content.Methods.Values.SelectMany(named => named);

    Members Load()
    {
        if (Module == null)
            return new(
                Name == "System.Object" || Element != null && !IsArray
                    ? null
                    : Program.Object,
                [], [], [], []);

        MetadataReader reader = Module.Reader;
        TypeDefinition definition = Definition;
        var context = new Generics(Arguments, []);
        ModType? parent = definition.BaseType.IsNil
            ? null
            : Module.Type(definition.BaseType, context);
        // Bcl.Exception dziedziczy po System.Exception, czyli po sobie.
        if (parent == this) parent = Program.Object;
        ModType[] interfaces =
        [
            .. definition.GetInterfaceImplementations()
                .Select(reader.GetInterfaceImplementation)
                .Select(found =>
                    Module.KnownType(found.Interface, context))
                .OfType<ModType>(),
        ];

        var fields = new List<ModField>(
            Kind == Kind.Ref ? parent?.Fields ?? [] : []);
        var statics = new List<ModField>();
        foreach (FieldDefinitionHandle field in definition.GetFields())
        {
            FieldDefinition found = reader.GetFieldDefinition(field);
            int copies = Module.InlineLength(definition);
            if (found.Attributes.HasFlag(FieldAttributes.Literal)) continue;
            bool isStatic = found.Attributes.HasFlag(FieldAttributes.Static);
            List<ModField> list = isStatic ? statics : fields;
            string fieldName = reader.GetString(found.Name);
            ModType type = found.DecodeSignature(Module, context);
            for (int i = 0; i < (isStatic ? 1 : copies); i++)
                list.Add(new(
                    this, field, fieldName, type, list.Count, isStatic));
        }

        var methods = definition.GetMethods()
            .Select(method => Program.Method(this, method, []))
            .GroupBy(method => method.Name)
            .ToDictionary(named => named.Key, named => named.ToArray());
        return new(parent, interfaces, [.. fields], [.. statics], methods);
    }

    /// <summary>Pole tego typu albo odziedziczone.</summary>
    public ModField? FindField(string field) =>
        Fields.LastOrDefault(found => found.Name == field)
        ?? Array.Find(Statics, found => found.Name == field)
        ?? Base?.FindField(field);

    /// <summary>Czy wartość typu from można wstawić w miejsce tego.</summary>
    public bool Accepts(ModType from)
    {
        if (from == this || this == Program.Object) return true;
        if (from.IsArray)
            return Name == "System.Array"
                || IsArray && Element!.Kind == Kind.Ref
                    && from.Element!.Kind == Kind.Ref
                    && Element.Accepts(from.Element)
                || IsInterface && Accepts(Program.ViewOf(from));
        if (from.Module == null)
            return from.Base != null && Accepts(from.Base)
                || Name is "System.IComparable`1" or "System.IEquatable`1"
                    && Arguments[0] == from
                || Name == "System.IComparable";
        if (SameUpToVariance(from)) return true;
        return from.Base != null && Accepts(from.Base)
            || IsInterface && from.Interfaces.Any(Accepts);
    }

    /// <summary>
    /// Czy to ten sam typ albo, dzięki "in" i "out" w parametrach, zgodny:
    /// IEnumerable&lt;string&gt; jest też IEnumerable&lt;object&gt;.
    /// </summary>
    bool SameUpToVariance(ModType from)
    {
        if (from == this) return true;
        if (from.Module != Module || from.Handle != Handle || Module == null)
            return false;
        GenericParameterHandleCollection parameters =
            Definition.GetGenericParameters();
        for (int i = 0; i < Arguments.Length; i++)
        {
            ModType wanted = Arguments[i], given = from.Arguments[i];
            if (wanted == given) continue;
            GenericParameterAttributes variance = Module.Reader
                .GetGenericParameter(parameters[i]).Attributes
                & GenericParameterAttributes.VarianceMask;
            bool fits = wanted.Kind == Kind.Ref && given.Kind == Kind.Ref
                && variance switch
                {
                    GenericParameterAttributes.Covariant =>
                        wanted.Accepts(given),
                    GenericParameterAttributes.Contravariant =>
                        given.Accepts(wanted),
                    _ => false,
                };
            if (!fits) return false;
        }
        return true;
    }

    /// <summary>
    /// Która metoda tego typu wykona się przy wirtualnym wywołaniu.
    /// </summary>
    public ModMethod Resolve(ModMethod called)
    {
        if (!called.IsVirtual) return called;
        if (overrides.TryGetValue(called, out ModMethod? found)) return found;
        found = called.Owner.IsInterface
            ? ResolveInterface(called)
            : ResolveClass(called);
        return overrides[called] = found;
    }

    ModMethod ResolveClass(ModMethod called)
    {
        var chain = new Stack<ModType>();
        for (ModType? type = this; type != null && type != called.Owner;
            type = type.Base) chain.Push(type);
        ModMethod current = called;
        foreach (ModType type in chain)
        {
            if (type.Explicit(called) is { } chosen)
            {
                current = chosen;
                continue;
            }
            ModMethod? same = type.Matching(current);
            if (same == null || !same.IsVirtual) continue;
            // "new virtual" zaczyna osobną metodę o tej samej nazwie.
            if (same.IsNewSlot) break;
            current = same;
        }
        return current;
    }

    ModMethod ResolveInterface(ModMethod called)
    {
        for (ModType? type = this; type != null; type = type.Base)
        {
            ModMethod? found = type.Explicit(called)
                ?? (type.Matching(called) is { IsVirtual: true } same
                    ? Resolve(same)
                    : null);
            if (found != null) return found;
        }
        return Program.OnBuiltIn(this, called) ?? (called.IsAbstract
            ? throw new UnsupportedException($"{this}: missing {called}")
            : called);
    }

    ModMethod? Matching(ModMethod wanted) => Methods(wanted.Name)
        .Select(method => method.With(wanted.Arguments))
        .FirstOrDefault(method => method != null
            && method.Parameters.SequenceEqual(wanted.Parameters));

    // Metoda podpięta wprost, na przykład "void IDisposable.Dispose()".
    ModMethod? Explicit(ModMethod wanted)
    {
        if (Module == null) return null;
        MetadataReader reader = Module.Reader;
        var context = new Generics(Arguments, wanted.Arguments);
        foreach (MethodImplementationHandle handle
            in Definition.GetMethodImplementations())
        {
            MethodImplementation link =
                reader.GetMethodImplementation(handle);
            if (Module.NameOf(link.MethodDeclaration) != wanted.Name
                || !Module.IsKnownOwner(link.MethodDeclaration, context))
                continue;
            ModMethod declared =
                Module.Method(link.MethodDeclaration, context);
            if (declared.Name == wanted.Name
                && declared.Parameters.Length == wanted.Parameters.Length
                && wanted.Owner.SameUpToVariance(declared.Owner))
                return Program.Method(
                    this, (MethodDefinitionHandle)link.MethodBody,
                    wanted.Arguments);
        }
        return null;
    }

    public override string ToString() => Element != null
        ? $"{Element}{(IsArray ? "[]" : "&")}"
        : Arguments.Length == 0
            ? Name
            : $"{Name}<{string.Join(", ", (object[])Arguments)}>";
}

/// <summary>Czym są T klasy i T metody w danym miejscu.</summary>
readonly record struct Generics(ModType[] Type, ModType[] Method);

/// <summary>Mod używa czegoś, czego interpreter nie ma.</summary>
sealed class UnsupportedException(string what)
    : Exception($"a mod cannot use this: {what}");
