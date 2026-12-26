namespace Kosmos;

/// <summary>
/// Funkcje, które na każdym procesorze i systemie dają co do bitu ten sam
/// wynik. <see cref="Math"/> oddaje sinus czy potęgę bibliotece systemu,
/// a każda zaokrągla ostatnią cyfrę po swojemu. Tu są tylko działania, które
/// norma IEEE 754 określa dokładnie: + - * / i pierwiastek.
/// </summary>
/// <remarks>
/// Wszystko, od czego zależy stan świata, liczy się tym. Błąd to kilka
/// ostatnich bitów.
/// </remarks>
static class Portable
{
    // π/2 i ln 2 w kawałkach: pierwszy ma końcowe bity równe zero, więc
    // pomnożony przez niedużą liczbę całkowitą jest dokładny.
    const double QuarterHigh = 1.57079632673412561417;
    const double QuarterLow = 6.07710050650619224932e-11;
    const double LogTwoHigh = 6.93147180369123816490e-1;
    const double LogTwoLow = 1.90821492927058770002e-10;
    const double LogTwo = 0.693147180559945309417;
    const double LogTen = 2.30258509299404568402;

    // Dalej kawałki π/2 przestają wystarczać.
    const double FarAngle = 1e6;

    // Do tylu wykładnik całkowity to zwykłe mnożenie, więc 2³ to równo 8.
    const double MostMultiplied = 1024;

    // Odwrotności silni, od 1/0!.
    static readonly double[] inverseFactorial = InverseFactorials(20);

    static double[] InverseFactorials(int count)
    {
        var result = new double[count];
        double factorial = 1;
        for (int i = 0; i < count; i++)
        {
            if (i > 0) factorial *= i;
            result[i] = 1 / factorial;
        }
        return result;
    }

    /// <summary>Sinus i cosinus kąta w radianach.</summary>
    // shortcut: dla kątów ponad milion radianów błąd rośnie razem z kątem;
    // dać dłuższe π, gdyby ktoś tak liczył.
    public static (double Sin, double Cos) SinCos(double angle)
    {
        if (!double.IsFinite(angle)) return (double.NaN, double.NaN);
        if (Math.Abs(angle) > FarAngle) angle %= Math.Tau;
        double turns = Math.Round(angle / (Math.PI / 2));
        double x = angle - turns * QuarterHigh - turns * QuarterLow;
        double sin = x * Series(x * x, first: 1, last: 17);
        double cos = Series(x * x, first: 0, last: 18);
        return ((long)turns & 3) switch
        {
            0 => (sin, cos),
            1 => (cos, -sin),
            2 => (-sin, -cos),
            _ => (-cos, sin),
        };
    }

    /// <summary>Wartość między a i b; double.Lerp używa FMA tylko tam, gdzie
    /// procesor je ma.</summary>
    /// <param name="a">Wynik dla part = 0.</param>
    /// <param name="b">Wynik dla part = 1.</param>
    /// <param name="part">Miejsce między nimi.</param>
    public static double Lerp(double a, double b, double part) =>
        a * (1 - part) + b * part;

    // Szereg Taylora sinusa (first = 1, bez pierwszego x) albo cosinusa.
    static double Series(double square, int first, int last)
    {
        double sum = 0;
        for (int i = last; i >= first; i -= 2)
            sum = inverseFactorial[i] - square * sum;
        return sum;
    }

    /// <summary>Sinus kąta w radianach.</summary>
    public static double Sin(double angle) => SinCos(angle).Sin;

    /// <summary>Cosinus kąta w radianach.</summary>
    public static double Cos(double angle) => SinCos(angle).Cos;

    /// <summary>Tangens kąta w radianach.</summary>
    public static double Tan(double angle)
    {
        var (sin, cos) = SinCos(angle);
        return sin / cos;
    }

    /// <summary>Kąt o podanym tangensie, od -π/2 do π/2.</summary>
    public static double Atan(double x)
    {
        if (double.IsInfinity(x)) return Math.CopySign(Math.PI / 2, x);
        if (Math.Abs(x) > 1)
            return Math.CopySign(Math.PI / 2, x) - Atan(1 / x);
        // Dwa razy połowa kąta, aż szereg szybko się kończy.
        double half = x / (1 + Math.Sqrt(1 + x * x));
        half /= 1 + Math.Sqrt(1 + half * half);
        double square = half * half, sum = 0;
        for (int i = 25; i >= 1; i -= 2) sum = 1.0 / i - square * sum;
        return 4 * half * sum;
    }

    /// <summary>Kąt kierunku (x, y), od -π do π.</summary>
    public static double Atan2(double y, double x)
    {
        if (double.IsNaN(x) || double.IsNaN(y)) return double.NaN;
        if (y == 0)
            return double.IsNegative(x) ? Math.CopySign(Math.PI, y) : y;
        if (double.IsInfinity(x) && double.IsInfinity(y))
            (x, y) = (Math.CopySign(1, x), Math.CopySign(1, y));
        // Dzieli się przez większą, żeby nie wyszła nieskończoność.
        if (Math.Abs(y) > Math.Abs(x))
            return Math.CopySign(Math.PI / 2, y) - Atan(x / y);
        double angle = Atan(y / x);
        return x > 0 ? angle : angle + Math.CopySign(Math.PI, y);
    }

    /// <summary>Kąt o podanym sinusie; NaN poza -1..1.</summary>
    public static double Asin(double x) =>
        Math.Abs(x) <= 1 ? Atan2(x, Math.Sqrt((1 - x) * (1 + x))) : double.NaN;

    /// <summary>Kąt o podanym cosinusie; NaN poza -1..1.</summary>
    public static double Acos(double x) =>
        Math.Abs(x) <= 1 ? Atan2(Math.Sqrt((1 - x) * (1 + x)), x) : double.NaN;

    /// <summary>e do potęgi x.</summary>
    public static double Exp(double x)
    {
        if (double.IsNaN(x)) return x;
        if (x > 710) return double.PositiveInfinity;
        if (x < -746) return 0;
        double power = Math.Round(x / LogTwo);
        double rest = x - power * LogTwoHigh - power * LogTwoLow;
        double sum = 0;
        for (int i = 14; i >= 0; i--) sum = inverseFactorial[i] + rest * sum;
        return Math.ScaleB(sum, (int)power);
    }

    /// <summary>Logarytm naturalny; NaN dla ujemnych.</summary>
    public static double Log(double x)
    {
        if (!Split(x, out double rest, out int power)) return EdgeLog(x);
        return power * LogTwoHigh + (rest + power * LogTwoLow);
    }

    /// <summary>Logarytm o podstawie 2; dla potęg dwójki dokładny.</summary>
    public static double Log2(double x) =>
        Split(x, out double rest, out int power)
            ? power + rest / LogTwo
            : EdgeLog(x);

    /// <summary>Logarytm dziesiętny; dla potęg dziesiątki dokładny.</summary>
    public static double Log10(double x)
    {
        double result = Log(x) / LogTen, whole = Math.Round(result);
        return double.IsFinite(result) && Math.Abs(result - whole) < 1e-12
            && Pow(10, whole) == x ? whole : result;
    }

    // Dzieli x na 2 do potęgi power i liczbę między √½ a √2, której
    // logarytm to rest.
    static bool Split(double x, out double rest, out int power)
    {
        (rest, power) = (0, 0);
        if (!(x > 0) || double.IsInfinity(x)) return false;
        power = Math.ILogB(x);
        double left = Math.ScaleB(x, -power);
        if (left > 1.4142135623730951)
        {
            left /= 2;
            power++;
        }
        rest = 2 * Atanh((left - 1) / (left + 1));
        return true;
    }

    static double EdgeLog(double x) =>
        x == 0 ? double.NegativeInfinity : x > 0 ? x : double.NaN;

    // Szereg dla |s| do 0,18.
    static double Atanh(double s)
    {
        double square = s * s, sum = 0;
        for (int i = 21; i >= 1; i -= 2) sum = 1.0 / i + square * sum;
        return s * sum;
    }

    /// <summary>x do potęgi power, z tymi samymi wyjątkami co
    /// <see cref="Math.Pow"/>.</summary>
    public static double Pow(double x, double power)
    {
        if (power == 0 || x == 1) return 1;
        if (double.IsNaN(x) || double.IsNaN(power)) return double.NaN;
        bool whole = Math.Floor(power) == power;
        if (whole && Math.Abs(power) <= MostMultiplied)
            return Multiplied(x, (int)power);
        if (double.IsInfinity(power))
            return Math.Abs(x) == 1 ? 1
                : Math.Abs(x) > 1 == power > 0 ? double.PositiveInfinity : 0;
        if (x == 0 || double.IsInfinity(x))
        {
            double edge = x == 0 == power > 0 ? 0 : double.PositiveInfinity;
            return double.IsNegative(x) && IsOdd(power) ? -edge : edge;
        }
        if (x > 0) return Exp(power * Log(x));
        if (!whole) return double.NaN;
        double size = Exp(power * Log(-x));
        return IsOdd(power) ? -size : size;
    }

    static bool IsOdd(double power) => Math.Abs(power % 2) == 1;

    static double Multiplied(double x, int power)
    {
        double result = 1;
        for (int left = Math.Abs(power); left > 0; left >>= 1)
        {
            if ((left & 1) != 0) result *= x;
            x *= x;
        }
        return power < 0 ? 1 / result : result;
    }

    /// <summary>Pierwiastek sześcienny, także z liczb ujemnych.</summary>
    public static double Cbrt(double x)
    {
        if (x == 0 || !double.IsFinite(x)) return x;
        double size = Math.Abs(x), root = Exp(Log(size) / 3);
        // Krok Newtona poprawia ostatnie cyfry.
        root -= (root - size / (root * root)) / 3;
        return Math.CopySign(root, x);
    }

    /// <summary>Sinus hiperboliczny.</summary>
    public static double Sinh(double x)
    {
        // Blisko zera różnica dwóch potęg gubi cyfry, a szereg nie.
        if (Math.Abs(x) < 1) return x * Series(-x * x, first: 1, last: 17);
        double half = Exp(Math.Abs(x) / 2);
        return Math.CopySign(half / 2 * half - 0.5 / half / half, x);
    }

    /// <summary>Cosinus hiperboliczny.</summary>
    public static double Cosh(double x)
    {
        double half = Exp(Math.Abs(x) / 2);
        return half / 2 * half + 0.5 / half / half;
    }

    /// <summary>Tangens hiperboliczny.</summary>
    public static double Tanh(double x) =>
        Math.Abs(x) > 20 ? Math.CopySign(1, x) : Sinh(x) / Cosh(x);

    /// <summary>Odwrotność <see cref="Sinh"/>.</summary>
    public static double Asinh(double x)
    {
        double size = Math.Abs(x);
        if (double.IsInfinity(x)) return x;
        return Math.CopySign(
            size < 0.3
                ? 2 * Atanh(size / (1 + Math.Sqrt(1 + size * size)))
                : size < 1e150
                    ? Log(size + Math.Sqrt(size * size + 1))
                    : Log(size) + LogTwo,
            x);
    }
}
