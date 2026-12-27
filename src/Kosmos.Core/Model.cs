using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Kosmos;

/// <summary>
/// Model 3D z pliku <c>models/*.model</c>, który zapisuje
/// <c>narzedzia/modele/bryla.py</c>. Zmieniać razem z nim.
/// </summary>
public sealed class Model
{
    /// <summary>Bajty na wierzchołek, jak ModelVertex w models.glsl.</summary>
    internal const int VertexSize = 32;

    const uint Magic = 0x4C444D4B;      // "KMDL"
    const uint Version = 2, UvVersion = 3;
    const int HeaderSize = 16;

    // Punkty są w pliku co 1/8192 m, a miejsca na powierzchni co 1/4096 m.
    const float PointStep = 1f / 8192, PlaceStep = 1f / 4096;
    const int MaxVertices = 2_000_000, MaxIndices = 6_000_000;
    const int MaxFile = 64 << 20;
    const float Farthest = 5000;        // m od początku układu

    /// <summary>KMDL 3 zawiera też UV dla mapy KPBR.</summary>
    internal bool HasUv { get; private init; }

    readonly Lazy<MeshTree> tree;
    readonly Lazy<Vector3D[]> extremes;
    readonly byte[]? packed;            // null = siatka powstała w grze
    (byte[] Vertices, uint[] Indices)? mesh;

    Model(byte[] vertices, uint[] indices, byte[]? packed = null)
    {
        this.packed = packed;
        mesh = (vertices, indices);
        (VertexBytes, IndexCount) = (vertices.Length, indices.Length);
        Low = new(float.MaxValue);
        High = new(float.MinValue);
        for (int i = 0; i < Count; i++)
        {
            Low = Vector3.Min(Low, Point(i));
            High = Vector3.Max(High, Point(i));
        }
        tree = new(() => new(
            [.. Indices.Select(index => Point((int)index))]));
        extremes = new(() => Hull.Farthest(
            [.. Enumerable.Range(0, Count).Select(Point).Distinct()
                .Select(Vector3D.From)]));
    }

    /// <summary>
    /// Siatka, której wierzchołki zmieniają się co klatkę; na początku
    /// niewidoczna.
    /// </summary>
    /// <param name="vertices">Ile ma wierzchołków.</param>
    /// <param name="indices">Trójkąty.</param>
    /// <param name="reach">Najdalej od początku układu, m.</param>
    internal static Model Moving(int vertices, uint[] indices, float reach) =>
        new(new byte[vertices * VertexSize], indices)
        {
            Low = new(-reach), High = new(reach),
        };

    /// <summary>Wierzchołki gotowe dla karty.</summary>
    internal byte[] Vertices => Mesh.Vertices;

    /// <summary>Trójkąty, po trzy numery wierzchołków.</summary>
    internal uint[] Indices => Mesh.Indices;

    /// <summary>Długość <see cref="Vertices"/>, bez rozpakowania.</summary>
    internal int VertexBytes { get; }

    /// <summary>Długość <see cref="Indices"/>, bez rozpakowania.</summary>
    internal int IndexCount { get; }

    /// <summary>Opcjonalna mapa obok siatki, bez danych pikseli.</summary>
    internal PartMap? Surface { get; private init; }

    // Setki modeli rozpakowanych naraz nie zmieszczą się w telefonie.
    (byte[] Vertices, uint[] Indices) Mesh =>
        mesh ??= Unpack(packed!, VertexBytes / VertexSize, IndexCount, HasUv);

    /// <summary>Zwalnia siatkę; wróci z postaci spakowanej, gdy znów
    /// będzie potrzebna.</summary>
    internal void Forget()
    {
        if (packed != null) mesh = null;
    }

    /// <summary>
    /// Trójkąty dla oglądających z daleka: drobiazgi mniejsze niż oczko
    /// siatki zlewają się w jeden punkt albo znikają.
    /// </summary>
    /// <param name="cell">Oczko, m.</param>
    internal uint[] Coarser(float cell)
    {
        ReadOnlySpan<uint> words =
            MemoryMarshal.Cast<byte, uint>(Vertices.AsSpan());
        uint[] indices = Indices;
        var points = new Vector3[Count];
        for (int i = 0; i < points.Length; i++)
            points[i] = MemoryMarshal.Read<Vector3>(
                Vertices.AsSpan(i * VertexSize));

        // Cienkie pręty kratownic mają długie krawędzie; zlane w poprzek
        // zniknęłyby całe, więc zostają, jakie są.
        float longest = 4 * cell * (4 * cell);
        var kept = new bool[points.Length];
        for (int i = 0; i < indices.Length; i++)
        {
            uint one = indices[i];
            uint two = indices[i % 3 == 2 ? i - 2 : i + 1];
            if (Vector3.DistanceSquared(points[one], points[two]) > longest)
                kept[one] = kept[two] = true;
        }

        var merged = new uint[points.Length];
        var found = new Dictionary<(int, int, int, uint), uint>();
        for (int i = 0; i < points.Length; i++)
        {
            merged[i] = (uint)i;
            if (kept[i]) continue;
            Vector3 at = points[i] / cell;
            // Najstarsze bity normalnej osobno trzymają obie strony blachy.
            uint side = words[i * (VertexSize / 4) + 3] & 0xC000C000;
            var key = (
                (int)MathF.Floor(at.X), (int)MathF.Floor(at.Y),
                (int)MathF.Floor(at.Z), side);
            if (!found.TryAdd(key, (uint)i)) merged[i] = found[key];
        }

        var result = new List<uint>(indices.Length / 4);
        for (int i = 0; i < indices.Length; i += 3)
        {
            uint a = merged[indices[i]], b = merged[indices[i + 1]],
                c = merged[indices[i + 2]];
            if (a != b && b != c && c != a) result.AddRange([a, b, c]);
        }
        return [.. result];
    }

    /// <summary>Drzewo trójkątów do zderzeń, liczone za pierwszym razem.
    /// </summary>
    internal MeshTree Tree => tree.Value;

    /// <summary>Skrajne punkty modelu, m.</summary>
    internal Vector3D[] Extremes => extremes.Value;

    /// <summary>Czy kula sięga prostopadłościanu modelu.</summary>
    internal bool IsNear(Vector3D center, double radius) =>
        center.X > Low.X - radius && center.X < High.X + radius
            && center.Y > Low.Y - radius && center.Y < High.Y + radius
            && center.Z > Low.Z - radius && center.Z < High.Z + radius;

    /// <summary>
    /// Miejsce, w którym kula dotyka siatki, gdy jej środek jest na
    /// zewnątrz; inaczej null.
    /// </summary>
    /// <param name="center">Środek w układzie modelu, m.</param>
    /// <param name="radius">Promień, m.</param>
    internal Vector3D? Touch(Vector3D center, double radius)
    {
        if (Tree.Nearest(center, radius) is not { } spot) return null;
        // Z wnętrza najbliższa ścianka leży dalej od osi niż środek kuli.
        Vector3D axis = new(
            (Low.X + High.X) / 2.0,
            Math.Clamp(center.Y, Low.Y, High.Y),
            (Low.Z + High.Z) / 2.0);
        return Vector3D.Dot(center - spot, center - axis) > 0
            ? spot : null;
    }

    /// <summary>Róg prostopadłościanu, w którym się mieści, m.</summary>
    public Vector3 Low { get; private init; }

    /// <summary>Przeciwny róg, m.</summary>
    public Vector3 High { get; private init; }

    /// <summary>Środek tego prostopadłościanu, m.</summary>
    public Vector3 Center => (Low + High) / 2;

    /// <summary>Promień kuli wokół środka, która go obejmuje, m.</summary>
    public float Radius => Vector3.Distance(Low, High) / 2;

    int Count => VertexBytes / VertexSize;

    Vector3 Point(int number) => MemoryMarshal.Read<Vector3>(
        Vertices.AsSpan(number * VertexSize));

    /// <summary>Wczytuje i sprawdza plik.</summary>
    /// <param name="path">Ścieżka pliku .model.</param>
    /// <exception cref="InvalidDataException">Plik jest zepsuty.</exception>
    public static Model Load(string path)
    {
        long length = new FileInfo(path).Length;
        Require(length is >= HeaderSize and <= MaxFile, path);
        byte[] file = File.ReadAllBytes(path);
        uint Header(int number) => BinaryPrimitives.ReadUInt32LittleEndian(
            file.AsSpan(4 * number));
        (uint vertices, uint indices) = (Header(2), Header(3));
        Require(
            Header(0) == Magic && Header(1) is Version or UvVersion
            && vertices is > 0 and <= MaxVertices
            && indices is > 0 and <= MaxIndices && indices % 3 == 0,
            path);

        bool hasUv = Header(1) == UvVersion;
        byte[] packed = file[HeaderSize..];
        (byte[] Vertices, uint[] Indices) mesh;
        try
        {
            mesh = Unpack(packed, (int)vertices, (int)indices, hasUv);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            throw Broken(path);
        }
        // Karta nie sprawdza numerów, więc zły czytałby cudzą pamięć.
        Require(Array.TrueForAll(mesh.Indices, i => i < vertices), path);
        string surface = Path.ChangeExtension(path, ".kpbr");
        var model = new Model(mesh.Vertices, mesh.Indices, packed)
        {
            HasUv = hasUv,
            Surface = hasUv ? PartMap.Open(surface) : null,
        };
        Vector3 reach = Vector3.Max(
            Vector3.Abs(model.Low), Vector3.Abs(model.High));
        Require(
            reach.X <= Farthest && reach.Y <= Farthest
                && reach.Z <= Farthest,
            path);
        model.Forget();
        return model;
    }

    // Każda kolumna liczb to różnice od poprzedniego wiersza, a jej bajty
    // leżą osobno: najpierw wszystkie najmłodsze. Tak pakują się 12 razy
    // lepiej niż wprost.
    static (byte[] Vertices, uint[] Indices) Unpack(
        byte[] packed, int vertices, int indices, bool hasUv)
    {
        using var stream = new ZLibStream(
            new MemoryStream(packed), CompressionMode.Decompress);
        var plain = new byte[vertices * VertexSize + indices * 4];
        stream.ReadExactly(plain);
        int at = 0;
        int[] Column(int count)
        {
            var result = new int[count];
            for (int i = 0, value = 0; i < count; i++)
                result[i] = value += plain[at + i]
                    | plain[at + count + i] << 8
                    | plain[at + 2 * count + i] << 16
                    | plain[at + 3 * count + i] << 24;
            at += 4 * count;
            return result;
        }

        var points = new byte[vertices * VertexSize];
        Span<uint> words = MemoryMarshal.Cast<byte, uint>(points.AsSpan());
        for (int word = 0; word < VertexSize / 4; word++)
        {
            // 0-2 punkt, 3 normalna, 4-5 miejsce, 6 barwa, 7 materiał.
            float step = word < 3 ? PointStep
                : !hasUv && word is 4 or 5 ? PlaceStep
                : 0;
            int[] column = Column(vertices);
            // Bit 31 materiału wybiera dekoder w models.glsl.
            if (word == 7)
                for (int i = 0; i < vertices; i++)
                    column[i] = (column[i] & 0x00FFFFFF)
                        | (hasUv ? int.MinValue : 0);
            for (int i = 0; i < vertices; i++)
                words[i * (VertexSize / 4) + word] = step > 0
                    ? BitConverter.SingleToUInt32Bits(column[i] * step)
                    : (uint)column[i];
        }
        return (points, Array.ConvertAll(Column(indices), i => (uint)i));
    }

    /// <summary>Gdzie promień pierwszy raz trafia w model.</summary>
    /// <param name="from">Początek promienia, m.</param>
    /// <param name="along">Kierunek, długości 1.</param>
    /// <returns>Odległość, m; null = nie trafia.</returns>
    public float? Hit(Vector3 from, Vector3 along)
    {
        Vector3 toCenter = Center - from;
        float middle = Vector3.Dot(toCenter, along);
        if (toCenter.LengthSquared() - middle * middle > Radius * Radius)
            return null;
        float nearest = float.MaxValue;
        for (int i = 0; i < Indices.Length; i += 3)
        {
            Vector3 corner = Point((int)Indices[i]);
            Vector3 one = Point((int)Indices[i + 1]) - corner;
            Vector3 two = Point((int)Indices[i + 2]) - corner;
            // Möller i Trumbore: współrzędne trafienia w trójkącie.
            Vector3 across = Vector3.Cross(along, two);
            float area = Vector3.Dot(one, across);
            if (MathF.Abs(area) < 1e-12f) continue;
            Vector3 offset = from - corner;
            float u = Vector3.Dot(offset, across) / area;
            if (u is < 0 or > 1) continue;
            Vector3 turned = Vector3.Cross(offset, one);
            float v = Vector3.Dot(along, turned) / area;
            if (v < 0 || u + v > 1) continue;
            float distance = Vector3.Dot(two, turned) / area;
            if (distance > 0) nearest = MathF.Min(nearest, distance);
        }
        return nearest < float.MaxValue ? nearest : null;
    }

    static void Require(bool condition, string path)
    {
        if (!condition) throw Broken(path);
    }

    static InvalidDataException Broken(string path) => new(
        $"models/{Path.GetFileName(path)}: broken model file");
}
