using System.Diagnostics.CodeAnalysis;

#pragma warning disable CS8597, CS0660, CS0661, CS8767, CS0108, CS0659, CS1718

// Odpowiedniki typów .NET, których używają mody. Interpreter zamienia
// przestrzeń System na Bcl, więc "System.Exception" z moda to Bcl.Exception.
namespace Bcl;

public delegate void Action();
public delegate void Action<in A>(A a);
public delegate void Action<in A, in B>(A a, B b);
public delegate void Action<in A, in B, in C>(A a, B b, C c);
public delegate void Action<in A, in B, in C, in D>(A a, B b, C c, D d);
public delegate R Func<out R>();
public delegate R Func<in A, out R>(A a);
public delegate R Func<in A, in B, out R>(A a, B b);
public delegate R Func<in A, in B, in C, out R>(A a, B b, C c);
public delegate R Func<in A, in B, in C, in D, out R>(A a, B b, C c, D d);
public delegate bool Predicate<in T>(T item);
public delegate int Comparison<in T>(T a, T b);

public interface IDisposable
{
    void Dispose();
}

public interface IEquatable<T>
{
    bool Equals(T? other);
}

public interface IComparable
{
    int CompareTo(object? other);
}

public interface IComparable<in T>
{
    int CompareTo(T? other);
}

public class EventArgs
{
    public static readonly EventArgs Empty = new();
}

public delegate void EventHandler(object? sender, EventArgs arguments);
public delegate void EventHandler<T>(object? sender, T arguments);

public enum StringSplitOptions
{
    None,
    RemoveEmptyEntries,
    TrimEntries,
}

// Dziedziczy po prawdziwym wyjątku tylko po to, żeby dało się go tu rzucić;
// dla interpretera to jeden i ten sam typ, bez typu bazowego.
public class Exception(string? message, Exception? inner) : System.Exception
{
    // Pierwsze pole, bo interpreter wpisuje tu treść własnych błędów.
    string? message = message;

    public Exception() : this(null, null) { }
    public Exception(string? message) : this(message, null) { }

    public override string Message => message ?? "Mod error";
    public new Exception? InnerException { get; } = inner;
    public override string ToString() => Message;
}

public class SystemException(string? m, Exception? inner)
    : Exception(m, inner)
{
    public SystemException() : this(null, null) { }
    public SystemException(string? message) : this(message, null) { }
}

public class ArgumentException(string? m, Exception? inner)
    : SystemException(m, inner)
{
    public ArgumentException() : this(null, (Exception?)null) { }
    public ArgumentException(string? m) : this(m, (Exception?)null) { }
    public ArgumentException(string? m, string? name)
        : this($"{m} ({name})", (Exception?)null) { }
}

public class ArgumentNullException(string? name)
    : ArgumentException("Missing value", name)
{
    public ArgumentNullException() : this(null) { }

    public static void ThrowIfNull(object? value, string? name = null)
    {
        if (value is null) throw new ArgumentNullException(name);
    }
}

public class ArgumentOutOfRangeException(string? name, string? m)
    : ArgumentException(m, name)
{
    public ArgumentOutOfRangeException() : this(null, "Out of range") { }
    public ArgumentOutOfRangeException(string? name)
        : this(name, "Out of range") { }
}

public class InvalidOperationException(string? m, Exception? inner)
    : SystemException(m, inner)
{
    public InvalidOperationException() : this(null, null) { }
    public InvalidOperationException(string? m) : this(m, null) { }
}

public class NotSupportedException(string? m) : SystemException(m)
{
    public NotSupportedException() : this(null) { }
}

public class NotImplementedException(string? m) : SystemException(m)
{
    public NotImplementedException() : this(null) { }
}

public class FormatException(string? m) : SystemException(m)
{
    public FormatException() : this(null) { }
}

public class ArithmeticException(string? m) : SystemException(m)
{
    public ArithmeticException() : this(null) { }
}

public class DivideByZeroException(string? m) : ArithmeticException(m)
{
    public DivideByZeroException() : this(null) { }
}

public class OverflowException(string? m) : ArithmeticException(m)
{
    public OverflowException() : this(null) { }
}

public class NullReferenceException(string? m) : SystemException(m)
{
    public NullReferenceException() : this(null) { }
}

public class IndexOutOfRangeException(string? m) : SystemException(m)
{
    public IndexOutOfRangeException() : this(null) { }
}

public class InvalidCastException(string? m) : SystemException(m)
{
    public InvalidCastException() : this(null) { }
}

public struct Nullable<T>(T value) where T : struct
{
    // Kolejność pól zna Machine.Box.
    readonly bool present = true;
    readonly T value = value;

    public readonly bool HasValue => present;

    public readonly T Value => present
        ? value
        : throw new InvalidOperationException("Nullable without a value");

    public readonly T GetValueOrDefault() => value;

    public readonly T GetValueOrDefault(T other) => present ? value : other;

    public override readonly string ToString() =>
        present ? value.ToString()! : "";

    public override readonly int GetHashCode() =>
        present ? value.GetHashCode() : 0;

    public override readonly bool Equals(object? other) =>
        present ? other is not null && value.Equals(other) : other is null;
}

public struct ValueTuple<A, B>(A a, B b)
{
    public A Item1 = a;
    public B Item2 = b;

    public readonly bool Equals(ValueTuple<A, B> other) =>
        base.Equals(other);
    public override readonly string ToString() => $"({Item1}, {Item2})";
}

public struct ValueTuple<A, B, C>(A a, B b, C c)
{
    public A Item1 = a;
    public B Item2 = b;
    public C Item3 = c;

    public readonly bool Equals(ValueTuple<A, B, C> other) =>
        base.Equals(other);
    public override readonly string ToString() =>
        $"({Item1}, {Item2}, {Item3})";
}

public struct ValueTuple<A, B, C, D>(A a, B b, C c, D d)
{
    public A Item1 = a;
    public B Item2 = b;
    public C Item3 = c;
    public D Item4 = d;

    public readonly bool Equals(ValueTuple<A, B, C, D> other) =>
        base.Equals(other);
    public override readonly string ToString() =>
        $"({Item1}, {Item2}, {Item3}, {Item4})";
}

// Kompilator używa ich przy łączeniu tekstów i w "params".
public readonly struct ReadOnlySpan<T>(T[] items, int start, int length)
{
    // Kolejność pól zna funkcja AsReadOnlySpan w Natives.cs.
    readonly T[] items = items;
    readonly int start = start;
    readonly int length = length;

    public ReadOnlySpan(T[] items) : this(items, 0, items.Length) { }
    public ReadOnlySpan(ref readonly T item) : this([item]) { }

    public int Length => length;
    public ref readonly T this[int index] =>
        ref items[SpanMath.Place(start, length, index)];

    public ReadOnlySpan<T> Slice(int from) => Slice(from, length - from);
    public ReadOnlySpan<T> Slice(int from, int count) =>
        new(items, SpanMath.Slice(start, length, from, count), count);

    public T[] ToArray()
    {
        var copy = new T[length];
        for (int i = 0; i < length; i++) copy[i] = items[start + i];
        return copy;
    }

    public static implicit operator ReadOnlySpan<T>(T[] items) => new(items);
}

public readonly struct Span<T>(T[] items, int start, int length)
{
    readonly T[] items = items;
    readonly int start = start;
    readonly int length = length;

    public Span(T[] items) : this(items, 0, items.Length) { }

    public int Length => length;
    public ref T this[int index] =>
        ref items[SpanMath.Place(start, length, index)];

    public Span<T> Slice(int from) => Slice(from, length - from);
    public Span<T> Slice(int from, int count) =>
        new(items, SpanMath.Slice(start, length, from, count), count);

    public T[] ToArray() => ((ReadOnlySpan<T>)this).ToArray();

    public static implicit operator Span<T>(T[] items) => new(items);
    public static implicit operator ReadOnlySpan<T>(Span<T> span) =>
        new(span.items, span.start, span.length);
}

static class SpanMath
{
    public static int Place(int start, int length, int index) =>
        index >= 0 && index < length
            ? start + index
            : throw new IndexOutOfRangeException();

    public static int Slice(int start, int length, int from, int count) =>
        from >= 0 && count >= 0 && from <= length - count
            ? start + from
            : throw new ArgumentOutOfRangeException(nameof(from));
}

/// <summary>Miejsce liczone od początku albo, jak ^1, od końca.</summary>
public readonly struct Index(int value, bool fromEnd = false)
{
    public int Value => value;
    public bool IsFromEnd => fromEnd;
    public int GetOffset(int length) => fromEnd ? length - value : value;
    public static implicit operator Index(int value) => new(value);
}

/// <summary>Zakres, na przykład 1..^1.</summary>
public readonly struct Range(Index start, Index end)
{
    public Index Start => start;
    public Index End => end;
    public static Range All => new(0, new(0, true));
    public static Range StartAt(Index start) => new(start, new(0, true));
    public static Range EndAt(Index end) => new(0, end);
}

public static class Math
{
    public const double PI = 3.14159265358979323846;

    public static int Abs(int a) => a < 0 ? checked(-a) : a;
    public static long Abs(long a) => a < 0 ? checked(-a) : a;
    public static float Abs(float a) => a <= 0 ? 0 - a : a;
    public static double Abs(double a) => a <= 0 ? 0 - a : a;

    public static int Sign(int a) => a > 0 ? 1 : a < 0 ? -1 : 0;
    public static int Sign(double a) => a > 0 ? 1 : a < 0 ? -1 : 0;

    public static int Min(int a, int b) => a < b ? a : b;
    public static long Min(long a, long b) => a < b ? a : b;
    public static float Min(float a, float b) => a < b || a != a ? a : b;
    public static double Min(double a, double b) => a < b || a != a ? a : b;

    public static int Max(int a, int b) => a > b ? a : b;
    public static long Max(long a, long b) => a > b ? a : b;
    public static float Max(float a, float b) => a > b || a != a ? a : b;
    public static double Max(double a, double b) => a > b || a != a ? a : b;

    public static int Clamp(int value, int min, int max) =>
        value < min ? min : value > max ? max : value;
    public static long Clamp(long value, long min, long max) =>
        value < min ? min : value > max ? max : value;
    public static float Clamp(float value, float min, float max) =>
        value < min ? min : value > max ? max : value;
    public static double Clamp(double value, double min, double max) =>
        value < min ? min : value > max ? max : value;
}

/// <summary>
/// Losowość z ziarnem, żeby u każdego gracza wyszło to samo. Liczby są inne
/// niż w .NET.
/// </summary>
public class Random(int seed)
{
    ulong state = (ulong)seed * 2 + 1;

    // SplitMix64.
    ulong Bits()
    {
        ulong z = state += 0x9E3779B97F4A7C15;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
        return z ^ (z >> 31);
    }

    public double NextDouble() => (Bits() >> 11) * (1.0 / (1L << 53));
    public int Next() => (int)(Bits() >> 33);
    public int Next(int max) => Next(0, max);
    public int Next(int min, int max) => max <= min
        ? min
        : (int)(min + (long)(Bits() % (ulong)((long)max - min)));
}

// Metody string; te na obiekcie dostają go jako pierwszy parametr.
public static class StringMethods
{
    public static System.ReadOnlySpan<char> op_Implicit(string text) =>
        text.ToCharArray();

    public static string Concat(
        System.ReadOnlySpan<char> a, System.ReadOnlySpan<char> b) =>
        Text(a) + Text(b);

    public static string Concat(
        System.ReadOnlySpan<char> a,
        System.ReadOnlySpan<char> b,
        System.ReadOnlySpan<char> c) =>
        Text(a) + Text(b) + Text(c);

    public static string Concat(
        System.ReadOnlySpan<char> a,
        System.ReadOnlySpan<char> b,
        System.ReadOnlySpan<char> c,
        System.ReadOnlySpan<char> d) =>
        Text(a) + Text(b) + Text(c) + Text(d);

    public static string Concat(System.ReadOnlySpan<string> parts) =>
        string.Concat(parts.ToArray());

    public static string Concat(System.ReadOnlySpan<object> parts) =>
        string.Concat(parts.ToArray());

    public static string Join(
        string separator, System.ReadOnlySpan<string> parts) =>
        string.Join(separator, parts.ToArray());

    public static string Join(
        string separator, System.ReadOnlySpan<object> parts) =>
        string.Join(separator, parts.ToArray());

    public static string Format(
        string format, System.ReadOnlySpan<object> parts) =>
        string.Format(format, parts.ToArray());

    static string Text(System.ReadOnlySpan<char> part) => new(part.ToArray());

    public static string Join<T>(string separator, IEnumerable<T> parts)
    {
        var texts = new List<string>();
        foreach (T part in parts) texts.Add(part?.ToString() ?? "");
        return string.Join(separator, texts.ToArray());
    }

    public static string Join(string separator, IEnumerable<string> parts) =>
        Join<string>(separator, parts);
}
