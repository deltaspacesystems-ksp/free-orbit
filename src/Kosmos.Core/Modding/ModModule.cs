using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Kosmos.Modding;

/// <summary>
/// Jeden plik DLL otwarty do czytania. System nigdy go nie uruchamia.
/// Zamienia numery z pliku na typy, pola i metody.
/// </summary>
sealed class ModModule : ISignatureTypeProvider<ModType, Generics>
{
    readonly PEReader file;

    /// <exception cref="InvalidDataException">To nie jest DLL .NET.
    /// </exception>
    public ModModule(ModProgram program, byte[] image)
    {
        Program = program;
        file = new(ImmutableArray.Create(image));
        if (!file.HasMetadata)
            throw new InvalidDataException("this is not a C# DLL");
        Reader = file.GetMetadataReader();
    }

    public ModProgram Program { get; }
    public MetadataReader Reader { get; }

    /// <summary>Treść metody.</summary>
    public MethodBodyBlock Body(int address) => file.GetMethodBody(address);

    /// <summary>Bajty, którymi wypełnia się tablicę stałych.</summary>
    public BlobReader Data(ModField field) => file
        .GetSectionData(Reader.GetFieldDefinition(field.Handle)
            .GetRelativeVirtualAddress())
        .GetReader();

    /// <summary>
    /// Pełna nazwa typu. Podstawki biblioteki gry noszą nazwy oryginałów:
    /// Bcl.Exception to "System.Exception".
    /// </summary>
    public string NameOf(TypeDefinitionHandle handle)
    {
        TypeDefinition type = Reader.GetTypeDefinition(handle);
        string name = Reader.GetString(type.Name);
        if (type.GetDeclaringType() is { IsNil: false } outer)
            return $"{NameOf(outer)}+{name}";
        string space = Reader.GetString(type.Namespace);
        if (space == "Bcl" || space.StartsWith("Bcl."))
            space = $"System{space[3..]}";
        return space == "" ? name : $"{space}.{name}";
    }

    /// <summary>Pełna nazwa typu z innego pliku.</summary>
    public string NameOf(TypeReferenceHandle handle)
    {
        TypeReference type = Reader.GetTypeReference(handle);
        string name = Reader.GetString(type.Name);
        if (type.ResolutionScope.Kind == HandleKind.TypeReference)
            return NameOf((TypeReferenceHandle)type.ResolutionScope)
                + $"+{name}";
        string space = Reader.GetString(type.Namespace);
        return space == "" ? name : $"{space}.{name}";
    }

    /// <summary>Sama nazwa metody albo pola, bez szukania typów.</summary>
    public string NameOf(EntityHandle member) => Reader.GetString(
        member.Kind == HandleKind.MethodDefinition
            ? Reader.GetMethodDefinition((MethodDefinitionHandle)member).Name
            : Reader.GetMemberReference((MemberReferenceHandle)member).Name);

    /// <summary>Typ o numerze z pliku.</summary>
    public ModType Type(EntityHandle handle, Generics context) =>
        handle.Kind switch
        {
            HandleKind.TypeDefinition =>
                Program.Type(this, (TypeDefinitionHandle)handle, []),
            HandleKind.TypeReference =>
                Program.Named(NameOf((TypeReferenceHandle)handle)),
            HandleKind.TypeSpecification => Reader
                .GetTypeSpecification((TypeSpecificationHandle)handle)
                .DecodeSignature(this, context),
            _ => throw new UnsupportedException($"typ {handle.Kind}"),
        };

    /// <summary>
    /// Typ albo null, gdy gra go nie ma. Klasy dopisywane przez kompilator
    /// mają interfejsy, których nikt nie używa; te po prostu pomijamy.
    /// </summary>
    public ModType? KnownType(EntityHandle handle, Generics context)
    {
        try
        {
            return Type(handle, context);
        }
        catch (UnsupportedException)
        {
            return null;
        }
    }

    /// <summary>Czy gra zna typ, do którego należy ta metoda.</summary>
    public bool IsKnownOwner(EntityHandle method, Generics context) =>
        method.Kind != HandleKind.MemberReference || KnownType(
            Reader.GetMemberReference((MemberReferenceHandle)method).Parent,
            context) != null;

    /// <summary>Pole o numerze z pliku.</summary>
    public ModField Field(EntityHandle handle, Generics context)
    {
        if (handle.Kind == HandleKind.FieldDefinition)
        {
            var field = (FieldDefinitionHandle)handle;
            FieldDefinition found = Reader.GetFieldDefinition(field);
            ModType owner = Program.Type(this, found.GetDeclaringType(), []);
            return owner.Fields.Concat(owner.Statics).First(
                known => known.Handle == field && known.Owner == owner);
        }
        MemberReference reference =
            Reader.GetMemberReference((MemberReferenceHandle)handle);
        ModType parent = Type(reference.Parent, context);
        string name = Reader.GetString(reference.Name);
        return parent.FindField(name)
            ?? throw new UnsupportedException($"{parent}.{name}");
    }

    /// <summary>Metoda o numerze z pliku.</summary>
    public ModMethod Method(EntityHandle handle, Generics context)
    {
        ModType[] arguments = [];
        if (handle.Kind == HandleKind.MethodSpecification)
        {
            MethodSpecification instance = Reader.GetMethodSpecification(
                (MethodSpecificationHandle)handle);
            arguments = [.. instance.DecodeSignature(this, context)];
            handle = instance.Method;
        }
        if (handle.Kind == HandleKind.MethodDefinition)
        {
            var method = (MethodDefinitionHandle)handle;
            TypeDefinitionHandle owner =
                Reader.GetMethodDefinition(method).GetDeclaringType();
            return Program.Method(
                Program.Type(this, owner, []), method, arguments);
        }
        MemberReference reference =
            Reader.GetMemberReference((MemberReferenceHandle)handle);
        ModType parent = Type(reference.Parent, context);
        MethodSignature<ModType> signature = reference.DecodeMethodSignature(
            this, new(parent.Arguments, arguments));
        return Program.Find(
            parent, Reader.GetString(reference.Name), signature, arguments);
    }

    /// <summary>
    /// Ile razy powtórzyć pole struktury: 1 albo liczba z [InlineArray].
    /// </summary>
    public int InlineLength(TypeDefinition type)
    {
        const int largest = 1024;
        foreach (CustomAttribute attribute in type.GetCustomAttributes()
            .Select(Reader.GetCustomAttribute))
        {
            if (attribute.Constructor.Kind != HandleKind.MemberReference)
                continue;
            EntityHandle owner = Reader.GetMemberReference(
                (MemberReferenceHandle)attribute.Constructor).Parent;
            if (owner.Kind != HandleKind.TypeReference
                || NameOf((TypeReferenceHandle)owner)
                    != "System.Runtime.CompilerServices.InlineArrayAttribute")
                continue;
            BlobReader value = Reader.GetBlobReader(attribute.Value);
            value.ReadUInt16();
            int length = value.ReadInt32();
            return length is > 0 and <= largest
                ? length
                : throw new UnsupportedException("such a large InlineArray");
        }
        return 1;
    }

    /// <summary>Nazwa stałej wyliczenia o tej wartości albo null.</summary>
    public string? ConstantName(TypeDefinitionHandle type, long value) =>
        Reader.GetTypeDefinition(type).GetFields()
            .Select(Reader.GetFieldDefinition)
            .Where(field => !field.GetDefaultValue().IsNil)
            .Where(field => ConstantOf(field) == value)
            .Select(field => Reader.GetString(field.Name))
            .FirstOrDefault();

    long ConstantOf(FieldDefinition field)
    {
        Constant constant = Reader.GetConstant(field.GetDefaultValue());
        return Reader.GetBlobReader(constant.Value)
            .ReadConstant(constant.TypeCode) switch
            {
                int number   => number,
                uint number  => (int)number,
                ulong number => (long)number,
                IConvertible number => number.ToInt64(null),
                _ => 0,
            };
    }

    // Dalej to, o co pyta czytnik sygnatur z .NET.

    ModType ISimpleTypeProvider<ModType>.GetPrimitiveType(
        PrimitiveTypeCode code) => Program.Named($"System.{code}");

    ModType ISimpleTypeProvider<ModType>.GetTypeFromDefinition(
        MetadataReader reader, TypeDefinitionHandle handle, byte kind) =>
        Program.Type(this, handle, []);

    ModType ISimpleTypeProvider<ModType>.GetTypeFromReference(
        MetadataReader reader, TypeReferenceHandle handle, byte kind) =>
        Program.Named(NameOf(handle));

    ModType ISignatureTypeProvider<ModType, Generics>.
        GetTypeFromSpecification(
            MetadataReader reader,
            Generics context,
            TypeSpecificationHandle handle,
            byte kind) => Type(handle, context);

    ModType ISZArrayTypeProvider<ModType>.GetSZArrayType(ModType element) =>
        Program.ArrayOf(element);

    ModType IConstructedTypeProvider<ModType>.GetArrayType(
        ModType element, ArrayShape shape) =>
        throw new UnsupportedException("tablice wielowymiarowe");

    ModType IConstructedTypeProvider<ModType>.GetByReferenceType(
        ModType element) => Program.AddressOf(element);

    ModType IConstructedTypeProvider<ModType>.GetPointerType(
        ModType element) => throw new UnsupportedException("pointers");

    ModType IConstructedTypeProvider<ModType>.GetGenericInstantiation(
        ModType type, ImmutableArray<ModType> arguments) =>
        Program.Type(type.Module!, type.Handle, [.. arguments]);

    // Bez podanych parametrów T udaje object; tak sprawdza się cały mod
    // przed grą i szuka metod po nazwie.
    ModType ISignatureTypeProvider<ModType, Generics>.
        GetGenericTypeParameter(Generics context, int index) =>
        context.Type.ElementAtOrDefault(index) ?? Program.Object;

    ModType ISignatureTypeProvider<ModType, Generics>.
        GetGenericMethodParameter(Generics context, int index) =>
        context.Method.ElementAtOrDefault(index) ?? Program.Object;

    ModType ISignatureTypeProvider<ModType, Generics>.
        GetFunctionPointerType(MethodSignature<ModType> signature) =>
        throw new UnsupportedException("function pointers");

    ModType ISignatureTypeProvider<ModType, Generics>.GetModifiedType(
        ModType modifier, ModType type, bool isRequired) => type;

    ModType ISignatureTypeProvider<ModType, Generics>.GetPinnedType(
        ModType type) => throw new UnsupportedException("fixed");
}
