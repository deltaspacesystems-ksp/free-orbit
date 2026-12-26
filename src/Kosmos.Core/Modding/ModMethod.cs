using System.Reflection;
using System.Reflection.Metadata;

namespace Kosmos.Modding;

/// <summary>
/// Metoda z podstawionymi parametrami typów. Ma albo treść w DLL-u, albo
/// odpowiednik w grze (<see cref="Native"/>).
/// </summary>
sealed class ModMethod(
    ModType owner,
    MethodDefinitionHandle handle,
    string name,
    ModType[] arguments,
    ModType[] parameters,
    ModType result,
    MethodAttributes attributes)
{
    Code? code;

    public readonly ModType Owner = owner;
    public readonly MethodDefinitionHandle Handle = handle;
    public readonly string Name = name;
    public readonly ModType[] Arguments = arguments;
    public readonly ModType[] Parameters = parameters;
    public readonly ModType Result = result;

    public Native? Native { get; init; }

    public bool IsStatic => attributes.HasFlag(MethodAttributes.Static);
    public bool IsVirtual => attributes.HasFlag(MethodAttributes.Virtual);
    public bool IsAbstract => attributes.HasFlag(MethodAttributes.Abstract);
    public bool IsNewSlot => attributes.HasFlag(MethodAttributes.NewSlot);

    /// <summary>Ile miejsc zajmują parametry razem z "this".</summary>
    public int Slots => Parameters.Length + (IsStatic ? 0 : 1);

    /// <summary>Treść; tłumaczona przy pierwszym wywołaniu.</summary>
    public Code Code => code ??= new Compiler(this).Compile();

    /// <summary>
    /// Ta sama metoda dla innych parametrów; null, gdy ma ich inną liczbę.
    /// </summary>
    public ModMethod? With(ModType[] arguments)
    {
        if (Arguments == arguments || Handle.IsNil) return this;
        int wanted = Owner.Module!.Reader.GetMethodDefinition(Handle)
            .GetGenericParameters().Count;
        return wanted == arguments.Length
            ? Owner.Program.Method(Owner, Handle, arguments)
            : null;
    }

    public override string ToString() => $"{Owner}.{Name}("
        + string.Join(", ", (object[])Parameters) + ")";
}

/// <summary>Funkcja gry, którą woła mod.</summary>
/// <param name="machine">Kto woła.</param>
/// <param name="method">Co mod chciał zawołać.</param>
/// <param name="arguments">Parametry, na początku "this".</param>
delegate Value Native(
    Machine machine, ModMethod method, Span<Value> arguments);

/// <summary>Metoda po przetłumaczeniu.</summary>
/// <param name="Instructions">Rozkazy.</param>
/// <param name="Handlers">Bloki catch i finally, od najgłębszych.</param>
/// <param name="Locals">Typy zmiennych.</param>
/// <param name="FrameSize">Ile miejsc na stosie zajmie wywołanie.</param>
sealed record Code(
    Instruction[] Instructions,
    Handler[] Handlers,
    ModType[] Locals,
    int FrameSize)
{
    /// <summary>Czy zmienne wystarczy na starcie wyzerować.</summary>
    public readonly bool HasPlainLocals =
        !Locals.Any(local => local.Kind == Kind.Struct);
}

/// <summary>Jeden rozkaz; znaczenie pól zależy od <see cref="Op"/>.</summary>
struct Instruction
{
    public Op Op;
    public int A;
    public long Bits;
    public object? Ref;
}

/// <summary>
/// Blok catch albo finally. Miejsca to numery rozkazów, koniec wyłącznie.
/// </summary>
sealed record Handler(
    ExceptionRegionKind Kind,
    int TryStart,
    int TryEnd,
    int Start,
    int End,
    ModType? Catches);

/// <summary>Rozkazy interpretera. A, Bits i Ref to pola rozkazu.</summary>
enum Op : byte
{
    /// <summary>Nic; zostaje po usuniętych przedrostkach.</summary>
    Skip,
    Pop,
    Duplicate,
    DuplicateStruct,

    /// <summary>Kładzie Bits i Ref.</summary>
    Constant,

    /// <summary>Kładzie liczbę Bits.</summary>
    ConstantNumber,

    // Parametry i zmienne: miejsce A w ramce. "Struct" kopiuje strukturę,
    // a "Number" nie rusza Ref, bo zapis odwołania kosztuje najwięcej.
    LoadSlot,
    LoadSlotStruct,
    LoadSlotNumber,
    StoreSlot,
    StoreSlotStruct,
    StoreSlotNumber,
    SlotAddress,

    // Pole A obiektu albo struktury ze stosu.
    LoadField,
    LoadFieldStruct,
    LoadFieldNumber,
    StoreField,
    StoreFieldStruct,
    StoreFieldNumber,
    FieldAddress,

    /// <summary>Zamienia adres struktury A miejsc niżej w nią samą.</summary>
    Follow,

    // Pole statyczne A typu Ref.
    LoadStatic,
    LoadStaticStruct,
    StoreStatic,
    StoreStaticStruct,
    StaticAddress,

    // Wartość pod adresem.
    LoadTarget,
    LoadTargetStruct,
    StoreTarget,
    StoreTargetStruct,
    ClearTarget,

    // Tablice o elementach typu Ref.
    NewArray,
    ArrayLength,
    LoadElement,
    LoadElementStruct,
    LoadElementNumber,
    StoreElement,
    StoreElementStruct,
    StoreElementNumber,
    ElementAddress,

    // Rachunki; A to działanie z Arithmetic.
    Binary,
    Unary,
    Convert,

    // Najczęstsze rachunki mają własne rozkazy.
    AddInt,
    SubtractInt,
    MultiplyInt,
    AndInt,
    AddDouble,
    SubtractDouble,
    MultiplyDouble,
    DivideDouble,
    IntToDouble,

    // Skoki do rozkazu A.
    Jump,
    JumpIf,
    JumpUnless,

    // Porównanie dwóch liczb i skok naraz; Bits to działanie z Arithmetic.
    JumpIfCompared,
    JumpUnlessCompared,
    JumpIfEqualInt,
    JumpUnlessEqualInt,
    JumpIfLessInt,
    JumpUnlessLessInt,
    JumpIfGreaterInt,
    JumpUnlessGreaterInt,

    /// <summary>Ref to tablica celów.</summary>
    Switch,

    // Wywołania metody Ref.
    Call,
    CallVirtual,
    CallNative,
    CallDelegate,
    Return,

    /// <summary>Uruchamia konstruktor statyczny typu Ref.</summary>
    Initialize,

    // Nowe obiekty; Ref to konstruktor.
    New,
    NewStruct,
    NewNative,
    NewDelegate,
    LoadFunction,
    LoadVirtualFunction,

    // Typ w Ref.
    Box,
    Unbox,
    UnboxAny,
    Cast,
    IsInstance,

    /// <summary>Pakuje "this", na które wskazuje adres A miejsc niżej.
    /// </summary>
    BoxThis,

    Throw,
    Rethrow,
    Leave,
    EndFinally,
}
