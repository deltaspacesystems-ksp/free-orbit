using System.Security.Cryptography;

namespace Kosmos;

// Portable ma liczyć dobrze i na każdym systemie tak samo.
public static partial class SelfCheck
{
    // Skrót wyników z wszystkich badanych liczb. Gdy na jakimś komputerze
    // wyjdzie inny, gra w sieci z nim będzie się rozjeżdżać.
    const string NumbersFingerprint = "37939841B3BAEDC7";

    static void CheckNumbers()
    {
        (string Name, Func<double, double> Ours, Func<double, double> Theirs,
            double From, double To)[] functions =
        [
            ("sin", Portable.Sin, Math.Sin, -400, 400),
            ("cos", Portable.Cos, Math.Cos, -400, 400),
            ("atan", Portable.Atan, Math.Atan, -30, 30),
            ("asin", Portable.Asin, Math.Asin, -1, 1),
            ("acos", Portable.Acos, Math.Acos, -1, 1),
            ("exp", Portable.Exp, Math.Exp, -300, 300),
            ("log", Portable.Log, Math.Log, 1e-6, 1e4),
            ("log2", Portable.Log2, Math.Log2, 1e-6, 1e4),
            ("log10", Portable.Log10, Math.Log10, 1e-6, 1e4),
            ("cbrt", Portable.Cbrt, Math.Cbrt, -1e6, 1e6),
            ("sinh", Portable.Sinh, Math.Sinh, -9, 9),
            ("tanh", Portable.Tanh, Math.Tanh, -9, 9),
            ("asinh", Portable.Asinh, Math.Asinh, -9, 9),
            ("pow", x => Portable.Pow(x, 1.22), x => Math.Pow(x, 1.22),
                1e-9, 1e4),
        ];
        const int count = 20_000;
        var results = new List<byte>();
        double worst = 0;
        string where = "";
        foreach (var (name, ours, theirs, from, to) in functions)
            for (int i = 0; i <= count; i++)
            {
                double x = from + (to - from) * i / count;
                double value = ours(x), right = theirs(x);
                results.AddRange(BitConverter.GetBytes(value));
                // Przy miejscach zerowych liczy się błąd bezwzględny.
                double error = Math.Abs(value - right)
                    / Math.Max(Math.Abs(right), 0.1);
                if (!(error > worst)) continue;
                (worst, where) = (error, $"{name}({x:G4})");
            }
        Check(
            "funkcje liczą dobrze",
            worst < 2e-13 && Portable.Pow(2, 10) == 1024
                && Portable.Log10(1000) == 3 && Portable.Log2(8) == 3
                && Portable.Cbrt(27) == 3 && KeepsEdges(),
            $"największy błąd {worst:E1} w {where}");

        string fingerprint = Convert.ToHexString(
            SHA256.HashData(results.ToArray()))[..16];
        Check(
            "liczby są takie same na każdym systemie",
            fingerprint == NumbersFingerprint,
            $"{results.Count / 8} wyników, odcisk {fingerprint}");
    }

    // Wyjątki, na których mod mógłby się potknąć.
    static bool KeepsEdges()
    {
        double[] odd =
        [
            0, -0.0, 1, -1, 2, -2, 0.5, -0.5, 3, -3, 1e300, -1e300, 1e-310,
            double.NaN, double.PositiveInfinity, double.NegativeInfinity,
        ];
        static bool Same(double a, double b) => a.Equals(b)
            || Math.Abs(a - b) <= 1e-12 * Math.Abs(b);
        return odd.All(x => odd.All(y =>
                Same(Portable.Atan2(x, y), Math.Atan2(x, y))
                && Same(Portable.Pow(x, y), Math.Pow(x, y))))
            && odd.All(x => Same(Portable.Log(x), Math.Log(x))
                && Same(Portable.Exp(x), Math.Exp(x))
                && Same(Portable.Asin(x), Math.Asin(x))
                && Same(Portable.Atan(x), Math.Atan(x))
                && Same(Portable.Cbrt(x), Math.Cbrt(x)));
    }
}
