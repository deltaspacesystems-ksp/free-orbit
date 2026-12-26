using System.Globalization;

namespace Kosmos.Modding;

// ToString, Equals i GetHashCode: tak samo dla liczb, struktur i obiektów.
sealed partial class Machine
{
    // Dłuższy tekst nie ma sensu na ekranie, a mógłby zająć całą pamięć.
    const int LongestFormat = 32, MostDigits = 99;

    /// <summary>Tekst jak z ToString; null daje pusty.</summary>
    public string Text(object? value, string? format = null)
    {
        if (value is null) return "";
        if (value is string text) return text;
        if (value is Instance { Type: { IsValue: true } type } box
            && type.Kind != Kind.Struct)
            return Number(type, box.Fields[0], format);
        ModMethod toString = program.ToStringMethod;
        Value self = Value.From(value);
        return (string?)Call(Dispatch(toString, ref self), self).Ref ?? "";
    }

    /// <summary>
    /// Liczba, znak, prawda albo stała wyliczenia. Zawsze z kropką, bo tekst
    /// nie może zależeć od języka systemu.
    /// </summary>
    public static string Number(ModType type, Value value, string? format)
    {
        CheckFormat(format);
        if (type.IsEnum && format is null or "" or "G"
            && type.IsEnum && type.Module!.ConstantName(
                type.Handle, value.Bits) is { } name)
            return name;
        IFormatProvider plain = CultureInfo.InvariantCulture;
        return type.Kind switch
        {
            Kind.Bool   => value.Bool ? "True" : "False",
            Kind.Char   => ((char)value.Bits).ToString(),
            Kind.Float  => value.Single.ToString(format, plain),
            Kind.Double => value.Double.ToString(format, plain),
            Kind.ULong  => ((ulong)value.Bits).ToString(format, plain),
            Kind.UInt   => ((uint)value.Bits).ToString(format, plain),
            Kind.Long   => value.Bits.ToString(format, plain),
            // Szesnastkowo ujemna liczba zależy od rozmiaru typu.
            Kind.SByte  => ((sbyte)value.Bits).ToString(format, plain),
            Kind.Short  => ((short)value.Bits).ToString(format, plain),
            _           => value.Int.ToString(format, plain),
        };
    }

    // "F999999999" zajęłoby gigabajt.
    static void CheckFormat(string? format)
    {
        if (format == null) return;
        bool isStandard = format.Length > 1 && char.IsAsciiLetter(format[0])
            && int.TryParse(format.AsSpan(1), out _);
        if (format.Length > LongestFormat || isStandard
            && int.Parse(format.AsSpan(1)) > MostDigits)
            throw new FormatException();
    }

    /// <summary>Składa tekst jak string.Format.</summary>
    public string Format(string format, ReadOnlySpan<Value> values)
    {
        var parts = new object?[values.Length];
        for (int i = 0; i < parts.Length; i++)
            parts[i] = new Part(this, values[i].Ref);
        return string.Format(CultureInfo.InvariantCulture, format, parts);
    }

    sealed class Part(Machine machine, object? value) : IFormattable
    {
        public string ToString(string? format, IFormatProvider? provider) =>
            machine.Text(value, format);
    }

    /// <summary>Equals z klasy object: struktury po polach.</summary>
    public bool AreEqual(object? a, object? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        if (a is string) return a.Equals(b);
        if (a is not Instance { Type.IsValue: true } left
            || b is not Instance right || right.Type != left.Type)
            return a is DelegateInstance first && b is DelegateInstance second
                && first.Calls.AsSpan().SequenceEqual(second.Calls);
        return AreEqual(left.Type, left.Fields[0], right.Fields[0]);
    }

    bool AreEqual(ModType type, Value a, Value b)
    {
        switch (type.Kind)
        {
            case Kind.Ref:
                return a.Ref == b.Ref || a.Ref != null && EqualsOf(a, b);
            case Kind.Double:
                return a.Double.Equals(b.Double);
            case Kind.Float:
                return a.Single.Equals(b.Single);
            case Kind.Struct:
                Value[] left = ((Instance)a.Ref!).Fields;
                Value[] right = ((Instance)b.Ref!).Fields;
                ModField[] fields = type.Fields;
                for (int i = 0; i < fields.Length; i++)
                    if (!AreEqual(fields[i].Type, left[i], right[i]))
                        return false;
                return true;
            default:
                return a.Bits == b.Bits;
        }
    }

    // Klasa mogła napisać własne Equals.
    bool EqualsOf(Value self, Value other) =>
        Call(
            Dispatch(program.EqualsMethod, ref self), self, other).Bool;

    /// <summary>GetHashCode, u każdego gracza taki sam.</summary>
    // shortcut: obiekty bez własnego GetHashCode mają wspólny skrót, więc
    // słownik z takimi kluczami przeszukuje je po kolei; zmienić na numery
    // obiektów, gdy mody zaczną trzymać ich tysiące.
    public int HashOf(object? value) => value switch
    {
        null          => 0,
        string text   => HashOf(text),
        Instance { Type.IsValue: true } box =>
            HashOf(box.Type, box.Fields[0]),
        _             => 1,
    };

    // Ten z .NET jest inny przy każdym uruchomieniu.
    static int HashOf(string text)
    {
        uint hash = 2166136261;
        foreach (char letter in text) hash = (hash ^ letter) * 16777619;
        return (int)hash;
    }

    int HashOf(ModType type, Value value)
    {
        if (type.Kind == Kind.Ref)
        {
            if (value.Ref == null) return 0;
            ModMethod hash = Dispatch(program.HashMethod, ref value);
            return Call(hash, value).Int;
        }
        // 0,0 i -0,0 są równe, więc muszą mieć ten sam skrót.
        if (type.Kind == Kind.Double && value.Double == 0
            || type.Kind == Kind.Float && value.Single == 0) return 0;
        if (type.Kind != Kind.Struct)
            return (int)(value.Bits ^ value.Bits >> 32);
        Value[] fields = ((Instance)value.Ref!).Fields;
        int combined = 17;
        for (int i = 0; i < fields.Length; i++)
            combined =
                combined * 31 + HashOf(type.Fields[i].Type, fields[i]);
        return combined;
    }
}
