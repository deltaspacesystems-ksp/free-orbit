namespace Kosmos;

/// <summary>
/// Głazy rozsypane wokół kamery. Każdy zawsze leży w tym samym miejscu, bo
/// wynika z numeru kratki, a nie z losowania w chwili rysowania.
/// </summary>
sealed class RockField
{
    /// <summary>Jeden głaz w układzie ciała.</summary>
    /// <param name="Place">Środek względem środka ciała, m.</param>
    /// <param name="Along">Oś X modelu.</param>
    /// <param name="Up">Oś Y modelu.</param>
    /// <param name="Size">Promień, m.</param>
    /// <param name="Shape">Numer modelu.</param>
    /// <param name="Reach">Z jakiej odległości znika, m.</param>
    public readonly record struct Rock(
        Vector3D Place, Vector3D Along, Vector3D Up, float Size, int Shape,
        double Reach);

    /// <summary>Liczba różnych modeli, od <c>glaz-0</c>.</summary>
    public const int Shapes = 6;

    // Im większe głazy, tym rzadsze i widoczne z większej odległości.
    readonly record struct Kind(
        double Cell, double Least, double Most, double Reach);

    static readonly Kind[] kinds =
    [
        new(5, 0.10, 0.45, 34), new(20, 0.4, 1.5, 140),
        new(90, 1.4, 5.0, 640),
    ];

    const int PerCell = 2, MostKept = 6000;

    readonly Dictionary<(int Kind, int Face, int I, int J), Rock[]> cells =
        [];
    Body? owner;

    /// <summary>Głazy w pobliżu miejsca.</summary>
    /// <param name="body">Ciało, po którym są rozsypane.</param>
    /// <param name="local">Kamera w układzie ciała, m.</param>
    /// <param name="free">Czy w tym kierunku nic nie stoi.</param>
    public IEnumerable<Rock> Around(
        Body body, Vector3D local, Func<Vector3D, bool> free) =>
        Scattered(body, local, 0, double.MaxValue, free);

    /// <summary>
    /// Głazy, o które można zahaczyć; drobne kamienie statek rozgniata.
    /// </summary>
    /// <param name="body">Ciało, po którym są rozsypane.</param>
    /// <param name="local">Miejsce w układzie ciała, m.</param>
    /// <param name="reach">Jak daleko od niego szukać, m.</param>
    /// <param name="free">Czy w tym kierunku nic nie stoi.</param>
    public IEnumerable<Rock> Within(
        Body body, Vector3D local, double reach, Func<Vector3D, bool> free) =>
        Scattered(body, local, 1, reach, free);

    IEnumerable<Rock> Scattered(
        Body body, Vector3D local, int smallest, double farthest,
        Func<Vector3D, bool> free)
    {
        if (body != owner || cells.Count > MostKept) cells.Clear();
        owner = body;
        double height = local.Length - body.Radius - body.TerrainAt(local);
        var (face, s, t) = CubeSides.OnCube(local);
        for (int kind = smallest; kind < kinds.Length; kind++)
        {
            Kind sort = kinds[kind];
            double range = Math.Min(sort.Reach, farthest + sort.Most);
            if (height > range) continue;
            double step = sort.Cell / body.Radius;
            int reach = (int)(range / sort.Cell) + 1;
            int column = (int)Math.Floor(s / step);
            int row = (int)Math.Floor(t / step);
            for (int j = row - reach; j <= row + reach; j++)
            for (int i = column - reach; i <= column + reach; i++)
            {
                var key = (kind, face, i, j);
                if (!cells.TryGetValue(key, out Rock[]? rocks))
                    cells[key] = rocks = Fill(body, key, step, free);
                foreach (Rock rock in rocks) yield return rock;
            }
        }
    }

    static Rock[] Fill(
        Body body, (int Kind, int Face, int I, int J) key, double step,
        Func<Vector3D, bool> free)
    {
        float share = body.Relief?.Rocks ?? 0;
        // Głazy leżą skupiskami, a między nimi jest prawie pusto.
        double here = Dice(key with { I = key.I >> 2, J = key.J >> 2 }, 90);
        double chance = share * here * 1.4;
        var rocks = new List<Rock>();
        for (int n = 0; n < PerCell; n++)
        {
            if (Dice(key, 10 * n) > chance) continue;
            Vector3D q = CubeSides.FromCube(
                key.Face,
                (key.I + Dice(key, 10 * n + 1)) * step,
                (key.J + Dice(key, 10 * n + 2)) * step).Unit;
            if (free(q)) rocks.Add(Lay(body, key, n, q));
        }
        return [.. rocks];
    }

    static Rock Lay(
        Body body, (int Kind, int Face, int I, int J) key, int n, Vector3D q)
    {
        Kind sort = kinds[key.Kind];
        double pick = Dice(key, 10 * n + 3);
        double size =
            sort.Least + (sort.Most - sort.Least) * pick * pick * pick;
        Vector3D side = Vector3D.Cross(
            q, Math.Abs(q.Z) < 0.9 ? new(0, 0, 1) : new(1, 0, 0)).Unit;
        (double sin, double cos) =
            Portable.SinCos(2 * Math.PI * Dice(key, 10 * n + 4));
        Vector3D along = side * cos + Vector3D.Cross(q, side) * sin;
        double sunk = 0.25 * size * Dice(key, 10 * n + 5);
        return new(
            q * (body.Radius + body.TerrainAt(q) - sunk), along, q,
            (float)size, (int)(Dice(key, 10 * n + 6) * Shapes), sort.Reach);
    }

    // Liczba 0..1 z numeru kratki.
    static double Dice((int Kind, int Face, int I, int J) key, int salt)
    {
        uint n = (uint)key.I * 1597334673u ^ (uint)key.J * 3812015801u
            ^ (uint)(key.Kind * 64 + key.Face * 8 + salt * 1024 + 1)
                * 2798796415u;
        n = (n ^ n >> 15) * 2246822519u;
        n = (n ^ n >> 13) * 3266489917u;
        return (n ^ n >> 16) / 4294967296.0;
    }
}
