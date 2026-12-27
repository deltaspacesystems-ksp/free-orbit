using System.Text.Json.Serialization;

namespace Kosmos;

/// <summary>
/// Rzeźba drobniejsza niż mapa wysokości: kratery albo wzgórza od kilometra
/// do centymetra. Kształt jest wymyślony, ale ten sam u wszystkich graczy.
/// </summary>
/// <example>
/// <code>"relief": { "craters": 1, "rocks": 0.6 }</code>
/// </example>
public sealed record Relief
{
    /// <summary>Kratery; 1 = tak wysokie jak na Księżycu.</summary>
    public float Craters { get; init; }

    /// <summary>
    /// Wzgórza wycięte wodą i wiatrem, 0..1. Na ciele z morzami rosną
    /// dopiero w głębi lądu.
    /// </summary>
    public float Hills { get; init; }

    /// <summary>Ile leży głazów, 0..1.</summary>
    public float Rocks { get; init; }

    /// <summary>O ile najwyżej podnosi albo obniża grunt, m.</summary>
    [JsonIgnore]
    public double Most =>
        (Craters + Hills) * ReliefMap.Range * ReliefMap.WidestTile * 1.3;
}

/// <summary>
/// Dwa kwadraty rzeźby, które powtarzają się bez szwów w czterech skalach.
/// Fizyka czyta je tak samo jak relief.glsl; zmieniać razem.
/// </summary>
/// <remarks>
/// Liczone tylko działaniami, które na każdym procesorze dają ten sam wynik,
/// bo stoją na nich statki.
/// </remarks>
static class ReliefMap
{
    /// <summary>Punkty na bok kwadratu.</summary>
    public const int Size = 1024;

    /// <summary>Numery kwadratów, jak w relief.glsl.</summary>
    public const int CraterLayer = 0, HillLayer = 1, Layers = 2;

    /// <summary>Ile boków kwadratu wart jest pełny zakres wysokości.
    /// </summary>
    public const double Range = 0.05;

    /// <summary>Bok największego kwadratu, m.</summary>
    public const double WidestTile = 8000;

    // Boki kwadratów, m; dzielą DETAIL_PERIOD.
    static readonly double[] tiles = [WidestTile, 1500, 240, 30];
    static readonly double[] craterShare = [0.8, 0.8, 0.7, 0.5];
    static readonly double[] hillShare = [1, 0, 0.4, 0.4];

    // Po tylu metrach wraca cały wzór, jak w common.glsl.
    const double Period = 24_000;

    // Na takiej wysokości wzgórza są pełne, m.
    const double FullHills = 1200;

    static readonly Lazy<float[]>[] heights =
    [
        new(() => Craters().Heights), new(Hills),
    ];

    /// <summary>Wysokość rzeźby w punkcie, m.</summary>
    /// <param name="relief">Jaka jest na tym ciele.</param>
    /// <param name="q">Kierunek od środka, długości 1.</param>
    /// <param name="radius">Promień ciała, m.</param>
    /// <param name="ground">Wysokość z mapy, m.</param>
    /// <param name="living">Czy ciało ma morza.</param>
    /// <param name="lunar">Czy rozsunąć kratery Księżyca.</param>
    public static double HeightAt(
        Relief relief, Vector3D q, double radius, double ground, bool living,
        bool lunar)
    {
        double hills = relief.Hills
            * (living ? Math.Clamp(ground / FullHills, 0, 1) : 1);
        Vector3D spot = q * radius;
        double x = Wrap(spot.X), y = Wrap(spot.Y), z = Wrap(spot.Z);
        Vector3D region = spot / 4070;
        double wx = Weight(q.X), wy = Weight(q.Y), wz = Weight(q.Z);
        double sum = 0;
        if (wx > 0) sum += wx * Plane(
            y, z, region.Y, region.Z, lunar, relief.Craters, hills);
        if (wy > 0) sum += wy * Plane(
            z, x, region.Z, region.X, lunar, relief.Craters, hills);
        if (wz > 0) sum += wz * Plane(
            x, y, region.X, region.Y, lunar, relief.Craters, hills);
        return sum / (wx + wy + wz);
    }

    static double Wrap(double meters) =>
        meters - Period * Math.Floor(meters / Period);

    // Ściana sześcianu, na którą patrzy ten kierunek; przy krawędziach
    // sąsiednie przechodzą w siebie.
    static double Weight(double along)
    {
        double four = along * along;
        four *= four;
        return Math.Max(four * four - 0.008, 0);
    }

    // Na 24 km musi wypaść całkowita liczba fal. Przesuwamy każdy
    // rząd i kolumnę osobno, bez drugiego odczytu mapy w małych skalach.
    static readonly double[] waves = [0, 5, 29, 233];

    static double LunarTile(
        double s, double t, double a, double b, int scale)
    {
        if (scale > 0)
        {
            double k = waves[scale] * tiles[scale] / Period;
            double x = Wave(s * k), y = Wave(t * k);
            return (0.44 + 0.13 * (x - y)) * Sample(
                heights[CraterLayer].Value, s + 0.09 * y, t - 0.09 * x);
        }
        double at = a + 0.683 * b + 0.21 * Wave(b * 0.37);
        int band = (int)Math.Floor(at);
        double part = Math.Clamp((at - band - 0.31) / 0.38, 0, 1);
        part *= part * (3 - 2 * part);
        double InBand(int id)
        {
            uint n = unchecked((uint)id * 1597334673u);
            n = unchecked((n ^ n >> 15) * 2246822519u);
            (double u, double v) = (n & 1) != 0 ? (t, s) : (s, t);
            return 0.48 * Sample(heights[CraterLayer].Value,
                u + (n & 65535) / 65536.0, v + (n >> 16) / 65536.0);
        }
        double first = InBand(band);
        return first + part * (InBand(band + 1) - first);
    }

    static double Plane(
        double u, double v, double a, double b, bool lunar,
        double craters, double hills)
    {
        double sum = 0;
        for (int i = 0; i < tiles.Length; i++)
        {
            double tile = tiles[i];
            (double s, double t) = i % 2 == 0 ? (u, v) : (v, u);
            s = s / tile + 0.37 * i;
            t = t / tile + 0.61 * i;
            double height = 0;
            if (craters > 0)
                height += craters * craterShare[i] * (lunar
                    ? LunarTile(s, t, a, b, i)
                    : Tile(CraterLayer, i, s, t, u, v));
            if (hills > 0 && hillShare[i] > 0)
                height += hills * hillShare[i] * Tile(
                    HillLayer, i, s, t, u, v);
            sum += height * tile;
        }
        return sum * Range;
    }

    // Największy kwadrat ma dwa ułożenia przemieszane plamami, żeby nie
    // było widać, że się powtarza.
    static double Tile(
        int layer, int scale, double s, double t, double u, double v)
    {
        float[] map = heights[layer].Value;
        double first = Sample(map, s, t);
        if (scale > 0) return first;
        double part = Patches(u, v);
        return part == 0 ? first
            : first + (Sample(map, t + 0.43, s + 0.19) - first) * part;
    }

    static double Patches(double u, double v)
    {
        double mix = 0.5
            + Wave((u + 0.31 * v) / Period * 5 + 0.2)
            + Wave((v - 0.27 * u) / Period * 4 + 0.7);
        // Tu okres nie jest pełny, więc brzeg bloku wygładza maska.
        mix *= Edge(u) * Edge(v);
        mix = Math.Clamp((mix - 0.4) / 0.2, 0, 1);
        return mix * mix * (3 - 2 * mix);
    }

    static double Edge(double at)
    {
        double from = Math.Min(at, Period - at) / 1500;
        return Math.Clamp(from, 0, 1);
    }

    // Gładka fala o okresie 1 i wysokości około 1.
    static double Wave(double x)
    {
        double f = x - Math.Floor(x) - 0.5;
        return 5.196 * f * (1 - 4 * f * f);
    }

    static double Sample(float[] map, double s, double t)
    {
        double x = (s - Math.Floor(s)) * Size - 0.5;
        double y = (t - Math.Floor(t)) * Size - 0.5;
        int column = (int)Math.Floor(x), row = (int)Math.Floor(y);
        double right = x - column, below = y - row;
        double At(int c, int r) =>
            map[(r & Size - 1) * Size + (c & Size - 1)];
        double top = At(column, row)
            + (At(column + 1, row) - At(column, row)) * right;
        double bottom = At(column, row + 1)
            + (At(column + 1, row + 1) - At(column, row + 1)) * right;
        return top + (bottom - top) * below;
    }

    /// <summary>
    /// Obrazy dla karty: na punkt cztery liczby 16-bitowe, czyli wysokość,
    /// dwa nachylenia i jasność.
    /// </summary>
    public static ushort[][] Texels()
    {
        var (craters, bright) = Craters();
        float[] hills = heights[HillLayer].Value;
        return [Pack(craters, bright), Pack(hills, Valleys(hills))];
    }

    static ushort[] Pack(float[] map, float[] bright)
    {
        var texels = new ushort[4 * map.Length];
        Parallel.For(0, Size, row =>
        {
            for (int column = 0; column < Size; column++)
            {
                float At(int c, int r) =>
                    map[(r & Size - 1) * Size + (c & Size - 1)];
                int at = row * Size + column;
                // Nachylenie w metrach na metr, przy każdym boku to samo.
                double toSlope = Size / 2.0 * Range;
                texels[4 * at] = Packed(map[at]);
                texels[4 * at + 1] = Packed(toSlope
                    * (At(column + 1, row) - At(column - 1, row)));
                texels[4 * at + 2] = Packed(toSlope
                    * (At(column, row + 1) - At(column, row - 1)));
                texels[4 * at + 3] = Packed(bright[at]);
            }
        });
        return texels;
    }

    static ushort Packed(double value) =>
        (ushort)(Math.Clamp(0.5 + 0.5 * value, 0, 1) * 65535 + 0.5);

    // Doliny są ciemniejsze od grzbietów.
    static float[] Valleys(float[] hills)
    {
        const int reach = 6;
        var result = new float[hills.Length];
        Parallel.For(0, Size, row =>
        {
            for (int column = 0; column < Size; column++)
            {
                float At(int c, int r) =>
                    hills[(r & Size - 1) * Size + (c & Size - 1)];
                float around = (At(column + reach, row)
                    + At(column - reach, row) + At(column, row + reach)
                    + At(column, row - reach)) / 4;
                result[row * Size + column] =
                    (At(column, row) - around) * 12;
            }
        });
        return result;
    }

    // ---- kratery ----

    // Powierzchnia, na którą tak długo spadały meteoryty, że każda wielkość
    // krateru zajmuje podobną część gruntu.
    static (float[] Heights, float[] Bright) Craters()
    {
        const double widest = Size / 12.0, narrowest = 2.4, share = 0.34;
        float[] map = Waves(cells: 6, octaves: 6, damping: 0, scale: 0.10);
        var bright = new float[map.Length];
        var random = new Dice(20_110_721);
        var all = new List<(double X, double Y, double R, double Age)>();
        for (double r = widest; r > narrowest; r /= 1.26)
        {
            int count = (int)(share / 3
                * Size * Size / (3.14159 * r * r) + random.Next());
            for (int i = 0; i < count; i++)
                all.Add((
                    random.Next() * Size, random.Next() * Size,
                    r * (0.9 + 0.2 * random.Next()), random.Next()));
        }
        // Najpierw stare; młody krater kasuje to, co pod nim.
        foreach (var (x, y, r, age) in
            all.OrderByDescending(crater => crater.Age))
            Strike(map, bright, x, y, r, age, random);
        return (map, bright);
    }

    static void Strike(
        float[] map, float[] bright, double x, double y, double r,
        double age, Dice random)
    {
        // Prawie wszystkie są już zasypane i rozmyte.
        double fresh = (1 - age) * (1 - age);
        fresh = 0.12 + 0.88 * fresh * fresh;
        double depth = 0.30 * r * fresh, rim = 0.075 * r * fresh;
        double flat = 0.15 + 0.3 * random.Next();
        const double farthest = 2.4;
        int reach = (int)(r * farthest) + 1;
        int column = (int)x, row = (int)y;
        // Wysokości w bokach kwadratu, a mapa trzyma je jako część Range.
        double toMap = 1 / (Size * Range);
        double floor = map[(row & Size - 1) * Size + (column & Size - 1)];
        for (int j = -reach; j <= reach; j++)
        for (int i = -reach; i <= reach; i++)
        {
            double dx = column + i - x, dy = row + j - y;
            double d = Math.Sqrt(dx * dx + dy * dy) / r;
            if (d > farthest) continue;
            int at = (row + j & Size - 1) * Size + (column + i & Size - 1);
            double shape, old = map[at];
            if (d < 1)
            {
                double bowl = Math.Max(d - flat, 0) / (1 - flat);
                shape = -depth + (depth + rim) * bowl * bowl;
                // Dno wyrównane do poziomu gruntu wokół.
                double kept = 1 - 0.75 * fresh * (1 - d * d);
                old = floor + (old - floor) * kept;
            }
            else
            {
                double fade = (farthest - d) / (farthest - 1);
                shape = rim * fade * fade / (d * d);
            }
            // Zaokrąglony wał: ostry załom mają tylko młode kratery.
            double ridge = Math.Abs(d - 1) / (0.22 - 0.12 * fresh);
            if (ridge < 1) shape -= 0.35 * rim * (1 - ridge) * (1 - ridge);
            map[at] = (float)(old + shape * toMap);
            double thrown = Math.Clamp((farthest - d) / 1.5, 0, 1);
            bright[at] += (float)((0.9 * fresh * fresh * thrown - 0.04)
                * (1 - Math.Abs(bright[at])));
        }
    }

    // ---- wzgórza ----

    static float[] Hills() =>
        Waves(cells: 4, octaves: 8, damping: 0.9, scale: 1.15);

    // Suma fal, w której strome miejsca nie dostają drobnych szczegółów, jak
    // na zboczach wygładzonych przez wodę.
    static float[] Waves(int cells, int octaves, double damping, double scale)
    {
        var result = new float[Size * Size];
        Parallel.For(0, Size, row =>
        {
            for (int column = 0; column < Size; column++)
            {
                double height = 0, strength = 0.5;
                double slopeX = 0, slopeY = 0;
                int across = cells;
                for (int i = 0; i < octaves; i++)
                {
                    var (value, dx, dy) = Smooth(
                        (column + 0.5) / Size * across,
                        (row + 0.5) / Size * across, across, i);
                    slopeX += dx;
                    slopeY += dy;
                    height += strength * value / (1 + damping
                        * (slopeX * slopeX + slopeY * slopeY));
                    strength *= 0.5;
                    across *= 2;
                }
                result[row * Size + column] = (float)(height * scale);
            }
        });
        return result;
    }

    // Szum -1..1 między losowymi węzłami i jego pochodne.
    static (double Value, double Dx, double Dy) Smooth(
        double x, double y, int period, int seed)
    {
        int column = (int)x, row = (int)y;
        double fx = x - column, fy = y - row;
        double ux = fx * fx * fx * (fx * (fx * 6 - 15) + 10);
        double uy = fy * fy * fy * (fy * (fy * 6 - 15) + 10);
        double vx = 30 * fx * fx * (fx * (fx - 2) + 1);
        double vy = 30 * fy * fy * (fy * (fy - 2) + 1);
        double a = Node(column, row, period, seed);
        double b = Node(column + 1, row, period, seed);
        double c = Node(column, row + 1, period, seed);
        double d = Node(column + 1, row + 1, period, seed);
        double twist = a - b - c + d;
        return (
            a + (b - a) * ux + (c - a) * uy + twist * ux * uy,
            vx * (b - a + twist * uy),
            vy * (c - a + twist * ux));
    }

    static double Node(int column, int row, int period, int seed)
    {
        uint n = (uint)(column % period) * 1597334673u
            ^ (uint)(row % period) * 3812015801u ^ (uint)seed * 2798796415u;
        n = (n ^ n >> 15) * 2246822519u;
        n = (n ^ n >> 13) * 3266489917u;
        return (n ^ n >> 16) / 2147483648.0 - 1;
    }

    // Własny generator, bo ciąg z System.Random może się kiedyś zmienić.
    sealed class Dice(ulong state)
    {
        /// <summary>Następna liczba 0..1.</summary>
        public double Next()
        {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
            return (state >> 11) / 9007199254740992.0;
        }
    }
}
