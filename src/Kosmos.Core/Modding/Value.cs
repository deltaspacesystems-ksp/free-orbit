namespace Kosmos.Modding;

/// <summary>
/// Jedna wartość w interpreterze: liczba w <see cref="Bits"/> albo obiekt
/// w <see cref="Ref"/>. Adres to tablica w Ref i numer miejsca w Bits.
/// </summary>
/// <remarks>
/// Liczby 32-bitowe leżą w Bits ze znakiem, float jako swoje 32 bity.
/// Struktura to <see cref="Instance"/>, który ma jednego właściciela: odczyt
/// ją kopiuje, a zapis przepisuje pola w miejscu.
/// </remarks>
struct Value
{
    public long Bits;
    public object? Ref;

    public readonly int Int => (int)Bits;
    public readonly bool Bool => Bits != 0;
    public readonly float Single => BitConverter.Int32BitsToSingle((int)Bits);

    public double Double
    {
        readonly get => BitConverter.Int64BitsToDouble(Bits);
        set => Bits = BitConverter.DoubleToInt64Bits(value);
    }

    public readonly string Text => (string)Ref!;

    public static Value From(object? reference) => new() { Ref = reference };
    public static Value From(long bits) => new() { Bits = bits };
    public static Value From(bool value) => new() { Bits = value ? 1 : 0 };

    public static Value From(float value) =>
        new() { Bits = BitConverter.SingleToInt32Bits(value) };

    public static Value From(double value) =>
        new() { Bits = BitConverter.DoubleToInt64Bits(value) };

    public static Value Address(Value[] container, long index) =>
        new() { Ref = container, Bits = index };

    /// <summary>Miejsce, na które wskazuje ten adres.</summary>
    public readonly ref Value Target => ref ((Value[])Ref!)[Bits];
}

/// <summary>
/// Obiekt klasy, struktura albo spakowana wartość. Spakowana ma typ
/// wartościowy i samą wartość w jedynym polu.
/// </summary>
sealed class Instance(ModType type, Value[] fields)
{
    public readonly ModType Type = type;
    public readonly Value[] Fields = fields;
}

/// <summary>Tablica jednowymiarowa.</summary>
sealed class ArrayInstance(ModType type, Value[] items)
{
    public readonly ModType Type = type;
    public readonly Value[] Items = items;
}

/// <summary>Delegat: jedno albo więcej wywołań po kolei.</summary>
sealed class DelegateInstance(
    ModType type, (object? Target, ModMethod Method)[] calls)
{
    public readonly ModType Type = type;
    public readonly (object? Target, ModMethod Method)[] Calls = calls;
}
