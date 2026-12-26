using System.Numerics;
using System.Runtime.CompilerServices;

namespace Kosmos;

/// <summary>
/// Światło nieba policzone raz dla ciała: ile światła odbitego w powietrzu
/// wiele razy dociera w każde miejsce i jak jasne jest całe niebo. Shader
/// odczytuje je z tabeli w common.glsl.
/// </summary>
/// <remarks>
/// Kolejne odbicia sumują się jak szereg geometryczny. To pomysł
/// Sébastiena Hillaire'a (2020, doi 10.1111/cgf.14050). Służy tylko do
/// obrazu, więc może się różnić między komputerami.
/// </remarks>
sealed class SkyLight
{
    /// <summary>Kolumny tabeli: wysokości gwiazdy.</summary>
    public const int Suns = 16;

    /// <summary>Wiersze tabeli: wysokości nad gruntem.</summary>
    public const int Heights = 6;

    /// <summary>Wysokość ostatniego wiersza, m.</summary>
    const double Highest = 60_000;

    // Pierwsza kolumna to pierwiastek z sinusa -0.25, ostatnia: zenit.
    const double LowestSun = -0.5;

    const int Directions = 48;
    const int Steps = 16;

    // Jak w atmosphere.glsl.
    const double HazeSinks = 5, OzoneLevel = 3.2, OzoneReach = 2;
    static readonly Vector3 OzoneTaken = new(0.65e-6f, 1.881e-6f, 0.085e-6f);

    // Średnia jasność morza i lądu; tyle światła wraca z dołu.
    const float Ground = 0.12f;

    // Tyle pośrednich sił burzy pyłowej ma własną tabelę.
    const int StormLevels = 12;

    static readonly ConditionalWeakTable<Body, SkyLight?[]> known = [];

    readonly double radius, top, scale;
    readonly Vector3 scatter, kept;     // kept: część, której pył nie zjada
    readonly bool dusty;
    readonly float haze, ozone;

    /// <summary>
    /// Dla każdego miejsca: światło odbite wiele razy, a za nimi wszystkimi
    /// średnia jasność nieba. Wzdłuż wiersza rośnie wysokość gwiazdy.
    /// </summary>
    public Vector4[] Table { get; } = new Vector4[2 * Suns * Heights];

    SkyLight(double radius, Atmosphere air, float storm)
    {
        (this.radius, top, scale) = (radius, air.Height, air.ScaleHeight);
        scatter = air.Dust is { } dust
            ? new((float)(dust.DepthIn(storm) / scale))
            : new Vector3(air.Scatter) * 1e-6f;
        dusty = air.Dust != null;
        kept = air.Dust?.Color.Linear ?? Vector3.One;
        (haze, ozone) = (air.Haze * 1e-6f, air.Ozone);
        Fill(0, Bounced);
        Fill(Suns * Heights, Sky);
    }

    /// <summary>Tabela ciała, które ma atmosferę.</summary>
    /// <param name="body">Ciało.</param>
    /// <param name="storm">Siła burzy pyłowej; bez niej 0 albo mniej.</param>
    public static SkyLight Of(Body body, float storm = 0)
    {
        SkyLight?[] levels =
            known.GetValue(body, _ => new SkyLight?[StormLevels + 1]);
        int level = (int)MathF.Round(Math.Clamp(storm, 0, 1) * StormLevels);
        return levels[level] ??= new(
            body.Radius, body.Atmosphere!, (float)level / StormLevels);
    }

    void Fill(int first, Func<double, double, Vector3> light)
    {
        for (int i = 0; i < Suns * Heights; i++)
        {
            double part = (double)(i / Suns) / (Heights - 1);
            double root = double.Lerp(
                LowestSun, 1, (double)(i % Suns) / (Suns - 1));
            Table[first + i] = new(
                light(part * part * Highest, root * Math.Abs(root)), 0);
        }
    }

    // Światło drugiego i wszystkich dalszych odbić, na jednostkę światła
    // gwiazdy.
    Vector3 Bounced(double altitude, double sun)
    {
        Vector3 second = Vector3.Zero, returned = Vector3.Zero;
        for (int i = 0; i < Directions; i++)
        {
            // Równe rozłożenie kierunków na kuli: spirala Fibonacciego.
            double up = 1 - (2 * i + 1.0) / Directions;
            Along(
                altitude, up, i * 2.39996323, sun, alike: true,
                out Vector3 light, out Vector3 share);
            second += light / Directions;
            returned += share / Directions;
        }
        return second / (Vector3.One - returned) + Seeping(altitude, sun);
    }

    // Światło, które przesącza się przez gruby pył, odbijając się od ziarna
    // do ziarna. Szereg wyżej go nie widzi, bo liczy pył tylko w pobliżu.
    // To przybliżenie dyfuzyjne: przechodzi 1 / (1 + 3/4 (1 - g) grubość).
    Vector3 Seeping(double altitude, double sun)
    {
        if (!dusty || sun <= 0) return Vector3.Zero;
        const double sideways = 0.35;       // 1 - g ziaren pyłu
        double depth = scatter.X * scale * Math.Exp(-altitude / scale)
            * sideways;
        double light = sun / Math.PI * (1 - Math.Exp(-depth))
            / (1 + 0.75 * depth);
        float bounces = (float)Math.Min(depth, 3);
        return (float)light * new Vector3(
            MathF.Pow(kept.X, bounces), MathF.Pow(kept.Y, bounces),
            MathF.Pow(kept.Z, bounces));
    }

    // Średnia jasność nieba widzianego z płaskiego gruntu.
    Vector3 Sky(double altitude, double sun)
    {
        Vector3 sum = Vector3.Zero;
        for (int i = 0; i < Directions; i++)
        {
            double up = Math.Sqrt((i + 0.5) / Directions);
            Along(
                altitude, up, i * 2.39996323, sun, alike: false,
                out Vector3 light, out _);
            sum += light / Directions;
        }
        return sum;
    }

    // Światło zebrane wzdłuż promienia. alike: powietrze rozprasza jednakowo
    // w każdą stronę i liczy się pierwsze odbicie; inaczej z kierunkiem
    // i z resztą odbić z tabeli. share to część światła, która po drodze
    // odbija się jeszcze raz.
    void Along(
        double altitude, double up, double around, double sun, bool alike,
        out Vector3 light, out Vector3 share)
    {
        (light, share) = (Vector3.Zero, Vector3.Zero);
        double from = radius + altitude;
        double toGround = Reach(from, up, radius);
        double length = toGround > 0
            ? toGround
            : FarSide(from, up, radius + top);
        double across = Math.Sqrt(Math.Max(1 - up * up, 0));
        double sunAcross = Math.Sqrt(Math.Max(1 - sun * sun, 0));
        double turn = up * sun + across * sunAcross * Math.Cos(around);
        const float even = (float)(1 / (4 * Math.PI));
        Vector3 air = alike
            ? new(even)
            : dusty ? DustGlow(turn)
            : new((float)(3 / (16 * Math.PI) * (1 + turn * turn)));
        float dust = alike
            ? even
            : (float)(0.65 * Focused(0.55, turn) + 0.35 * Focused(0.85, turn));

        Vector3 depth = Vector3.Zero;
        for (int i = 0; i < Steps; i++)
        {
            // Kroki rosną z odległością, bo powietrze jest gęste blisko.
            double start = (double)i / Steps, end = (i + 1.0) / Steps;
            float stride = (float)((end * end - start * start) * length);
            double at = (start * start + end * end) / 2 * length;
            double center = Math.Sqrt(from * from + at * at
                + 2 * from * at * up);
            double height = Math.Max(center - radius, 0);
            double sunHere = (from * sun + at * turn) / center;

            Vector3 clean = scatter * (float)Math.Exp(-height / scale);
            float low = haze * (float)(
                HazeSinks * Math.Exp(-height / scale * HazeSinks));
            Vector3 taken = clean + new Vector3(low) + OzoneTaken * ozone
                * (float)Math.Max(
                    1 - Math.Abs(height / scale - OzoneLevel) / OzoneReach,
                    0);
            Vector3 thick = Vector3.Max(taken * stride, new(1e-6f));
            Vector3 left =
                Exp(-depth) * (Vector3.One - Exp(-thick)) / thick;
            Vector3 star = Star(height, sunHere);
            Vector3 lit = star
                * (clean * kept * air + new Vector3(low * dust));
            Vector3 all = clean * kept + new Vector3(low);
            if (!alike) lit += all * Read(height, sunHere);
            light += left * lit * stride;
            share += left * all * stride;
            depth += taken * stride;
        }
        if (toGround <= 0) return;
        double landed = Math.Max((from * sun + length * turn) / radius, 0);
        light += Exp(-depth) * Star(0, landed)
            * (float)(landed * Ground / Math.PI);
    }

    // Tabela odbić między policzonymi miejscami, jak w atmosphere.glsl.
    Vector3 Read(double altitude, double sun)
    {
        double root = Math.Sign(sun) * Math.Sqrt(Math.Abs(sun));
        double x = Math.Clamp((root - LowestSun) / (1 - LowestSun), 0, 1)
            * (Suns - 1);
        double y = Math.Sqrt(Math.Clamp(altitude / Highest, 0, 1))
            * (Heights - 1);
        int left = Math.Min((int)x, Suns - 2);
        int low = Math.Min((int)y, Heights - 2);
        Vector4 Row(int row) => Vector4.Lerp(
            Table[row * Suns + left], Table[row * Suns + left + 1],
            (float)(x - left));
        Vector4 found = Vector4.Lerp(Row(low), Row(low + 1), (float)(y - low));
        return new(found.X, found.Y, found.Z);
    }

    // Ile światła gwiazdy dochodzi na wysokość; zero w cieniu ciała.
    Vector3 Star(double altitude, double sun)
    {
        double from = radius + altitude;
        if (Reach(from, sun, radius) > 0) return Vector3.Zero;
        double length = FarSide(from, sun, radius + top);
        const int steps = 8;
        Vector3 depth = Vector3.Zero;
        for (int i = 0; i < steps; i++)
        {
            double start = (double)i / steps, end = (i + 1.0) / steps;
            double at = (start * start + end * end) / 2 * length;
            double height = Math.Max(
                Math.Sqrt(from * from + at * at + 2 * from * at * sun)
                    - radius, 0) / scale;
            depth += (float)((end * end - start * start) * length)
                * (scatter * (float)Math.Exp(-height)
                    + new Vector3(haze * (float)(
                        HazeSinks * Math.Exp(-height * HazeSinks)))
                    + OzoneTaken * ozone * (float)Math.Max(
                        1 - Math.Abs(height - OzoneLevel) / OzoneReach, 0));
        }
        return Exp(-depth);
    }

    // Odległość do kuli przed promieniem; 0, gdy ją mija.
    static double Reach(double from, double up, double sphere)
    {
        double inside = sphere * sphere - from * from * (1 - up * up);
        if (up >= 0 || inside <= 0) return 0;
        return Math.Max(-from * up - Math.Sqrt(inside), 0);
    }

    // Odległość do wyjścia z kuli, w której promień się zaczyna.
    static double FarSide(double from, double up, double sphere) =>
        -from * up + Math.Sqrt(Math.Max(
            sphere * sphere - from * from * (1 - up * up), 0));

    static double Focused(double focus, double turn) =>
        (1 - focus * focus) / (4 * Math.PI * Math.Pow(
            1 + focus * focus - 2 * focus * turn, 1.5));

    // Jak dustGlow w atmosphere.glsl.
    static Vector3 DustGlow(double turn)
    {
        double wide = Focused(0.5, turn);
        return new Vector3(
            (float)(wide + Focused(0.62, turn)),
            (float)(wide + Focused(0.75, turn)),
            (float)(wide + Focused(0.88, turn))) / 2;
    }

    static Vector3 Exp(Vector3 v) => new(
        MathF.Exp(v.X), MathF.Exp(v.Y), MathF.Exp(v.Z));
}
