namespace Kosmos.Modding;

/// <summary>Działanie na dwóch liczbach albo porównanie.</summary>
enum BinaryOp
{
    Add,
    Subtract,
    Multiply,
    Divide,
    DivideUnsigned,
    Remainder,
    RemainderUnsigned,
    And,
    Or,
    Xor,
    ShiftLeft,
    ShiftRight,
    ShiftRightUnsigned,
    AddChecked,
    AddCheckedUnsigned,
    SubtractChecked,
    SubtractCheckedUnsigned,
    MultiplyChecked,
    MultiplyCheckedUnsigned,
    Equal,
    Greater,
    GreaterUnsigned,
    Less,
    LessUnsigned,
}

/// <summary>Działanie na jednej liczbie.</summary>
enum UnaryOp
{
    Negate,
    Not,
}

/// <summary>Jak liczba leży na stosie obliczeń.</summary>
enum Number
{
    Int,
    Long,
    Float,
    Double,
    Reference,
}

/// <summary>
/// Rachunki dokładnie takie, jak w .NET. Kod działania to operacja razy
/// osiem plus <see cref="Number"/>, żeby wystarczył jeden switch.
/// </summary>
static class Arithmetic
{
    /// <summary>Znacznik "checked" w kodzie zamiany.</summary>
    public const int Checked = 1 << 10;

    /// <summary>Znacznik "liczba na wejściu jest bez znaku".</summary>
    public const int FromUnsigned = 1 << 11;

    public static int Code(BinaryOp op, Number number) =>
        (int)op * 8 + (int)number;

    public static int Code(UnaryOp op, Number number) =>
        (int)op * 8 + (int)number;

    public static int Code(Kind target, Number number) =>
        (int)target * 8 + (int)number;

    public static Number NumberOf(Kind kind) => kind switch
    {
        <= Kind.UInt               => Number.Int,
        Kind.Long or Kind.ULong    => Number.Long,
        Kind.Float                 => Number.Float,
        Kind.Double                => Number.Double,
        _                          => Number.Reference,
    };

    /// <summary>Liczy a = a op b.</summary>
    public static void Apply(int code, ref Value a, in Value b)
    {
        var op = (BinaryOp)(code >> 3);
        a = (Number)(code & 7) switch
        {
            Number.Int    => Ints(op, a.Int, b.Int),
            Number.Long   => Longs(op, a.Bits, b.Bits),
            Number.Float  => Floats(op, a.Single, b.Single),
            Number.Double => Doubles(op, a.Double, b.Double),
            _ => Value.From(op switch
            {
                BinaryOp.Equal => ReferenceEquals(a.Ref, b.Ref),
                _              => !ReferenceEquals(a.Ref, b.Ref),
            }),
        };
    }

    static Value Ints(BinaryOp op, int a, int b) => op switch
    {
        BinaryOp.Add                => Value.From(a + b),
        BinaryOp.Subtract           => Value.From(a - b),
        BinaryOp.Multiply           => Value.From(a * b),
        BinaryOp.Divide             => Value.From(a / b),
        BinaryOp.DivideUnsigned     => Value.From((int)((uint)a / (uint)b)),
        BinaryOp.Remainder          => Value.From(a % b),
        BinaryOp.RemainderUnsigned  => Value.From((int)((uint)a % (uint)b)),
        BinaryOp.And                => Value.From(a & b),
        BinaryOp.Or                 => Value.From(a | b),
        BinaryOp.Xor                => Value.From(a ^ b),
        BinaryOp.ShiftLeft          => Value.From(a << b),
        BinaryOp.ShiftRight         => Value.From(a >> b),
        BinaryOp.ShiftRightUnsigned => Value.From(a >>> b),
        BinaryOp.AddChecked         => Value.From(checked(a + b)),
        BinaryOp.SubtractChecked    => Value.From(checked(a - b)),
        BinaryOp.MultiplyChecked    => Value.From(checked(a * b)),
        BinaryOp.AddCheckedUnsigned =>
            Value.From((int)checked((uint)a + (uint)b)),
        BinaryOp.SubtractCheckedUnsigned =>
            Value.From((int)checked((uint)a - (uint)b)),
        BinaryOp.MultiplyCheckedUnsigned =>
            Value.From((int)checked((uint)a * (uint)b)),
        BinaryOp.Equal              => Value.From(a == b),
        BinaryOp.Greater            => Value.From(a > b),
        BinaryOp.GreaterUnsigned    => Value.From((uint)a > (uint)b),
        BinaryOp.Less               => Value.From(a < b),
        _                           => Value.From((uint)a < (uint)b),
    };

    // Przesunięcie long ma drugi składnik int, stąd rzutowania.
    static Value Longs(BinaryOp op, long a, long b) => op switch
    {
        BinaryOp.Add                => Value.From(a + b),
        BinaryOp.Subtract           => Value.From(a - b),
        BinaryOp.Multiply           => Value.From(a * b),
        BinaryOp.Divide             => Value.From(a / b),
        BinaryOp.DivideUnsigned     =>
            Value.From((long)((ulong)a / (ulong)b)),
        BinaryOp.Remainder          => Value.From(a % b),
        BinaryOp.RemainderUnsigned  =>
            Value.From((long)((ulong)a % (ulong)b)),
        BinaryOp.And                => Value.From(a & b),
        BinaryOp.Or                 => Value.From(a | b),
        BinaryOp.Xor                => Value.From(a ^ b),
        BinaryOp.ShiftLeft          => Value.From(a << (int)b),
        BinaryOp.ShiftRight         => Value.From(a >> (int)b),
        BinaryOp.ShiftRightUnsigned => Value.From(a >>> (int)b),
        BinaryOp.AddChecked         => Value.From(checked(a + b)),
        BinaryOp.SubtractChecked    => Value.From(checked(a - b)),
        BinaryOp.MultiplyChecked    => Value.From(checked(a * b)),
        BinaryOp.AddCheckedUnsigned =>
            Value.From((long)checked((ulong)a + (ulong)b)),
        BinaryOp.SubtractCheckedUnsigned =>
            Value.From((long)checked((ulong)a - (ulong)b)),
        BinaryOp.MultiplyCheckedUnsigned =>
            Value.From((long)checked((ulong)a * (ulong)b)),
        BinaryOp.Equal              => Value.From(a == b),
        BinaryOp.Greater            => Value.From(a > b),
        BinaryOp.GreaterUnsigned    => Value.From((ulong)a > (ulong)b),
        BinaryOp.Less               => Value.From(a < b),
        _                           => Value.From((ulong)a < (ulong)b),
    };

    // "Unsigned" przy ułamkach znaczy: prawda także, gdy któraś to NaN.
    static Value Floats(BinaryOp op, float a, float b) => op switch
    {
        BinaryOp.Add             => Value.From(a + b),
        BinaryOp.Subtract        => Value.From(a - b),
        BinaryOp.Multiply        => Value.From(a * b),
        BinaryOp.Divide          => Value.From(a / b),
        BinaryOp.Remainder       => Value.From(a % b),
        BinaryOp.Equal           => Value.From(a == b),
        BinaryOp.Greater         => Value.From(a > b),
        BinaryOp.GreaterUnsigned => Value.From(!(a <= b)),
        BinaryOp.Less            => Value.From(a < b),
        BinaryOp.LessUnsigned    => Value.From(!(a >= b)),
        _ => throw new InvalidOperationException("złe działanie"),
    };

    static Value Doubles(BinaryOp op, double a, double b) => op switch
    {
        BinaryOp.Add             => Value.From(a + b),
        BinaryOp.Subtract        => Value.From(a - b),
        BinaryOp.Multiply        => Value.From(a * b),
        BinaryOp.Divide          => Value.From(a / b),
        BinaryOp.Remainder       => Value.From(a % b),
        BinaryOp.Equal           => Value.From(a == b),
        BinaryOp.Greater         => Value.From(a > b),
        BinaryOp.GreaterUnsigned => Value.From(!(a <= b)),
        BinaryOp.Less            => Value.From(a < b),
        BinaryOp.LessUnsigned    => Value.From(!(a >= b)),
        _ => throw new InvalidOperationException("złe działanie"),
    };

    /// <summary>Liczy a = op a.</summary>
    public static void Apply(int code, ref Value a)
    {
        bool negate = (UnaryOp)(code >> 3) == UnaryOp.Negate;
        a = (Number)(code & 7) switch
        {
            Number.Int    => Value.From(negate ? -a.Int : ~a.Int),
            Number.Long   => Value.From(negate ? -a.Bits : ~a.Bits),
            Number.Float  => Value.From(-a.Single),
            Number.Double => Value.From(-a.Double),
            _ => throw new InvalidOperationException("złe działanie"),
        };
    }

    /// <summary>Zamienia liczbę na inny rodzaj.</summary>
    /// <param name="code">
    /// Kod z <see cref="Code(Kind, Number)"/> i ewentualne znaczniki.
    /// </param>
    /// <param name="a">Liczba, w miejscu.</param>
    public static void Convert(int code, ref Value a)
    {
        var target = (Kind)(code >> 3 & 0x1F);
        var from = (Number)(code & 7);
        bool unsigned = (code & FromUnsigned) != 0;
        if (target is Kind.Float or Kind.Double)
        {
            double wide = from switch
            {
                Number.Float  => a.Single,
                Number.Double => a.Double,
                Number.Int    => unsigned ? (uint)a.Int : a.Int,
                _             => unsigned ? (ulong)a.Bits : a.Bits,
            };
            // Long prosto na float, bo przez double zaokrągla dwa razy.
            float narrow = from == Number.Long
                ? unsigned ? (ulong)a.Bits : a.Bits
                : (float)wide;
            a = target == Kind.Float ? Value.From(narrow) : Value.From(wide);
            return;
        }
        if (from is Number.Float or Number.Double)
        {
            double number = from == Number.Float ? a.Single : a.Double;
            a = Value.From((code & Checked) != 0
                ? CheckedFrom(target, number)
                : Truncated(target, number));
            return;
        }
        long bits = from == Number.Int && (unsigned || target == Kind.ULong)
            && (code & Checked) == 0 || from == Number.Int && unsigned
            ? (uint)a.Int
            : a.Bits;
        a = Value.From((code & Checked) != 0
            ? CheckedFrom(target, bits, unsigned)
            : Truncated(target, bits));
    }

    static long Truncated(Kind target, long a) => target switch
    {
        Kind.SByte                 => (sbyte)a,
        Kind.Byte or Kind.Bool     => (byte)a,
        Kind.Short                 => (short)a,
        Kind.UShort or Kind.Char   => (ushort)a,
        Kind.Int or Kind.UInt      => (int)a,
        _                          => a,
    };

    static long Truncated(Kind target, double a) => target switch
    {
        Kind.Long  => (long)a,
        Kind.ULong => (long)(ulong)a,
        Kind.UInt  => (int)(uint)a,
        _          => Truncated(target, (int)a),
    };

    static long CheckedFrom(Kind target, long a, bool unsigned) => checked(
        unsigned && a < 0
            ? target == Kind.ULong ? a : throw new OverflowException()
            : target switch
            {
                Kind.SByte  => (sbyte)a,
                Kind.Byte   => (byte)a,
                Kind.Short  => (short)a,
                Kind.UShort => (ushort)a,
                Kind.Int    => (int)a,
                Kind.UInt   => unchecked((int)checked((uint)a)),
                Kind.ULong  => (long)(ulong)a,
                _           => a,
            });

    static long CheckedFrom(Kind target, double a) => checked(target switch
    {
        Kind.SByte  => (sbyte)a,
        Kind.Byte   => (byte)a,
        Kind.Short  => (short)a,
        Kind.UShort => (ushort)a,
        Kind.Int    => (int)a,
        Kind.UInt   => unchecked((int)checked((uint)a)),
        Kind.ULong  => unchecked((long)checked((ulong)a)),
        _           => (long)a,
    });
}
