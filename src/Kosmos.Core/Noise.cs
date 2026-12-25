namespace Kosmos;

/// <summary>
/// Szum 3D dla shaderów, bez szwów na krawędziach. Liczony raz przy starcie,
/// bo na karcie, w każdym pikselu, byłby za drogi.
/// </summary>
static class Noise
{
    /// <summary>Liczba punktów na krawędź sześcianu.</summary>
    public const int Size = 128;

    /// <summary>Bajty na punkt.</summary>
    public const int Channels = 4;

    // Wyrównuje siłę fal: odchylenie standardowe jednej oktawy to 0.185.
    const float WaveStrength = 0.62f;

    /// <summary>
    /// Cztery bajty na punkt: kształt chmury (Perlin-Worley), drobne strzępy
    /// (Worley), gładkie fale i dwie drobniejsze oktawy tych fal. Kształt ma
    /// równomierny rozkład 0..1, więc "coverage" w plikach to naprawdę
    /// ułamek zakrytego nieba. Fale leżą wokół środka zakresu.
    /// </summary>
    public static byte[] Volume()
    {
        const int layer = Size * Size;
        var puffs = Cells.OfPeriods(4, 8, 16);
        var wisps = Cells.OfPeriods(6, 13, 28);
        var shape = new float[layer * Size];
        var result = new byte[shape.Length * Channels];
        Parallel.For(0, Size, z =>
        {
            float w = (z + 0.5f) / Size;
            for (int i = 0; i < layer; i++)
            {
                float u = (i % Size + 0.5f) / Size;
                float v = (i / Size + 0.5f) / Size;
                int at = z * layer + i;
                float slow = Gradient(u, v, w, 8);
                float middle = Gradient(u, v, w, 16);
                float fast = Gradient(u, v, w, 32);
                shape[at] = Gradient(u, v, w, 4) * 0.6f
                    + slow * 0.3f
                    + middle * 0.15f
                    + puffs[0].Nearness(u, v, w) * 0.6f
                    + puffs[1].Nearness(u, v, w) * 0.3f
                    + puffs[2].Nearness(u, v, w) * 0.1f;
                result[Channels * at + 1] = ToByte(
                    (wisps[0].Roundness(u, v, w) * 0.52f
                    + wisps[1].Roundness(u, v, w) * 0.30f
                    + wisps[2].Roundness(u, v, w) * 0.18f) * 1.6f - 0.65f);
                result[Channels * at + 2] =
                    ToByte(0.5f + slow * WaveStrength);
                result[Channels * at + 3] = ToByte(
                    0.5f + (middle * 0.5f + fast * 0.25f) * WaveStrength);
            }
        });
        Equalize(shape, result);
        return result;
    }

    static byte ToByte(float value) =>
        (byte)(Math.Clamp(value, 0, 1) * 255 + 0.5f);

    // Zamienia wartości na ich miejsce w kolejności, 0..255.
    static void Equalize(float[] values, byte[] result)
    {
        const int bins = 1 << 16;
        float low = values.Min();
        float scale = (bins - 1) / (values.Max() - low);
        var below = new long[bins];
        foreach (float value in values) below[(int)((value - low) * scale)]++;
        for (int bin = 1; bin < bins; bin++) below[bin] += below[bin - 1];
        for (int i = 0; i < values.Length; i++)
        {
            long rank = below[(int)((values[i] - low) * scale)];
            result[Channels * i] = (byte)(255 * rank / values.Length);
        }
    }

    // Losowe środki komórek siatki, policzone z góry. period to liczba
    // komórek na krawędź.
    sealed class Cells(int period)
    {
        readonly float[] centers = PlaceCenters(period);

        public static Cells[] OfPeriods(params int[] periods) =>
            [.. periods.Select(period => new Cells(period))];

        static float[] PlaceCenters(int period)
        {
            var placed = new float[period * period * period * 3];
            for (int i = 0; i < placed.Length; i += 3)
            {
                int cell = i / 3;
                var random = Split(Hash(
                    cell % period, cell / period % period,
                    cell / (period * period), period, salt: 1));
                placed[i]     = random.X / 1024f;
                placed[i + 1] = random.Y / 1024f;
                placed[i + 2] = random.Z / 1024f;
            }
            return placed;
        }

        // Szum komórkowy: 1 w środku komórki, 0 daleko od niego.
        public float Nearness(float u, float v, float w) =>
            1 - MathF.Sqrt(1 - Roundness(u, v, w));

        // To samo, ale każda komórka jest okrągła jak kłąb, a nie spiczasta.
        public float Roundness(float u, float v, float w)
        {
            (u, v, w) = (u * period, v * period, w * period);
            int cellX = (int)u, cellY = (int)v, cellZ = (int)w;
            float nearest = 1;
            for (int z = cellZ - 1; z <= cellZ + 1; z++)
            for (int y = cellY - 1; y <= cellY + 1; y++)
            for (int x = cellX - 1; x <= cellX + 1; x++)
            {
                int i = 3 * (Wrap(x) + period * (Wrap(y) + period * Wrap(z)));
                float dx = x + centers[i] - u;
                float dy = y + centers[i + 1] - v;
                float dz = z + centers[i + 2] - w;
                nearest = MathF.Min(nearest, dx * dx + dy * dy + dz * dz);
            }
            return 1 - nearest;
        }

        int Wrap(int cell) =>
            cell < 0 ? cell + period : cell < period ? cell : cell - period;
    }

    // Liczba losowa dla węzła siatki; zawija się co period węzłów.
    static uint Hash(int x, int y, int z, int period, uint salt)
    {
        uint hash = (uint)(x % period) * 1597334673u
            ^ (uint)(y % period) * 3812015801u
            ^ (uint)(z % period) * 2798796415u
            ^ salt * 2654435769u
            ^ (uint)period * 40503u;
        hash ^= hash >> 16;
        hash *= 2246822519u;
        hash ^= hash >> 13;
        hash *= 3266489917u;
        return hash ^ hash >> 16;
    }

    // Trzy niezależne liczby 0..1023 z jednego skrótu.
    static (uint X, uint Y, uint Z) Split(uint hash) =>
        (hash & 1023, hash >> 10 & 1023, hash >> 20 & 1023);

    // Szum Perlina: gładkie przejścia między losowymi nachyleniami w węzłach.
    static float Gradient(float u, float v, float w, int period)
    {
        (u, v, w) = (u * period, v * period, w * period);
        int x = (int)u, y = (int)v, z = (int)w;
        float fx = u - x, fy = v - y, fz = w - z;

        float Corner(int dx, int dy, int dz)
        {
            uint hash = Hash(x + dx, y + dy, z + dz, period, salt: 2);
            var random = Split(hash);
            return (random.X / 511.5f - 1) * (fx - dx)
                + (random.Y / 511.5f - 1) * (fy - dy)
                + (random.Z / 511.5f - 1) * (fz - dz);
        }
        float AlongX(int dy, int dz) =>
            float.Lerp(Corner(0, dy, dz), Corner(1, dy, dz), Ease(fx));
        float AlongY(int dz) =>
            float.Lerp(AlongX(0, dz), AlongX(1, dz), Ease(fy));

        return float.Lerp(AlongY(0), AlongY(1), Ease(fz));
    }

    static float Ease(float t) => t * t * (3 - 2 * t);
}
