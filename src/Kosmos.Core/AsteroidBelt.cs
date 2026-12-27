using System.Buffers.Binary;
using System.Numerics;

namespace Kosmos;

/// <summary>
/// Kilka tysięcy prawdziwych planetoid i ciał Pasa Kuipera z pliku
/// <c>sky/*.belt</c>, do pokazania na mapie. Nic nie ważą i niczego nie
/// zasłaniają: największe planetoidy są zwykłymi ciałami w <c>bodies/</c>.
/// Plik robi narzedzia/pas.py.
/// </summary>
public sealed class AsteroidBelt
{
    const double AstronomicalUnit = 1.495978707e11;     // m
    const int HeaderSize = 8, Fields = 7, MaxCount = 8192;

    // Kierunki do perycentrum i w bok od niego, długie jak półosie orbity.
    readonly record struct Path(
        Vector3D Toward, Vector3D Aside, double Eccentricity,
        double Start, double Motion, float Brightness);

    readonly Path[] paths;

    /// <summary>Ile jest planetoid.</summary>
    public int Count => paths.Length;

    /// <summary>Czyta orbity.</summary>
    /// <param name="file">Plik .belt.</param>
    /// <exception cref="InvalidDataException">Plik jest zepsuty.</exception>
    public AsteroidBelt(string file)
    {
        byte[] bytes = File.ReadAllBytes(file);
        int count = bytes.Length >= HeaderSize
            && bytes.AsSpan().StartsWith("FBLT"u8)
                ? BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4))
                : -1;
        if (count is < 0 or > MaxCount
            || bytes.Length != HeaderSize + count * Fields * sizeof(float))
            throw new InvalidDataException(
                $"sky/{System.IO.Path.GetFileName(file)}: "
                + "this is not an asteroid belt");
        paths = [.. Enumerable.Range(0, count).Select(i => Read(
            bytes.AsSpan(HeaderSize + i * Fields * sizeof(float))))];
        if (Array.Exists(paths, path => !double.IsFinite(path.Motion)
            || path.Eccentricity is not (>= 0 and < 1)))
            throw new InvalidDataException(
                $"sky/{System.IO.Path.GetFileName(file)}: bad orbit");
    }

    static Path Read(ReadOnlySpan<byte> bytes)
    {
        Span<double> field = stackalloc double[Fields];
        for (int i = 0; i < Fields; i++)
            field[i] = BinaryPrimitives.ReadSingleLittleEndian(
                bytes[(i * sizeof(float))..]);
        double e = field[1], semiMajor = field[0] * AstronomicalUnit;
        var orbit = new BodyOrbit
        {
            Around      = "",
            Distance    = semiMajor,
            Inclination = double.RadiansToDegrees(field[2]),
            Node        = double.RadiansToDegrees(field[3]),
            Periapsis   = double.RadiansToDegrees(field[4]),
        };
        var (toward, aside) = orbit.Plane(-BodyAxes.Fixed.South);
        return new(
            toward * semiMajor,
            aside * (semiMajor * Math.Sqrt(1 - e * e)), e, field[5],
            Portable.Pow(semiMajor, -1.5), (float)field[6]);
    }

    /// <summary>Położenie względem gwiazdy, m.</summary>
    /// <param name="number">Numer planetoidy, od zera.</param>
    /// <param name="time">Czas świata, s.</param>
    /// <param name="starMu">G razy masa gwiazdy, m³/s².</param>
    public Vector3D PlaceAt(int number, double time, double starMu)
    {
        Path path = paths[number];
        double mean = Math.IEEERemainder(
            path.Start + path.Motion * Math.Sqrt(starMu) * time, Math.Tau);
        // Równanie Keplera metodą Newtona; na kropkę trzy kroki wystarczą.
        double e = path.Eccentricity, angle = mean + e * Portable.Sin(mean);
        for (int i = 0; i < 3; i++)
            angle -= (angle - e * Portable.Sin(angle) - mean)
                / (1 - e * Portable.Cos(angle));
        return path.Toward * (Portable.Cos(angle) - e)
            + path.Aside * Portable.Sin(angle);
    }

    /// <summary>Jasność kropki, 0 do 1; duże ciała są jaśniejsze.</summary>
    public float BrightnessOf(int number) => paths[number].Brightness;
}
