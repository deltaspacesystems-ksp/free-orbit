using System.Buffers.Binary;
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
    const uint Version = 1;
    const int HeaderSize = 16;
    const int MaxVertices = 2_000_000, MaxIndices = 6_000_000;
    const float Farthest = 5000;        // m od początku układu

    readonly Lazy<MeshTree> tree;
    readonly Lazy<Vector3D[]> extremes;

    Model(byte[] vertices, uint[] indices)
    {
        (Vertices, Indices) = (vertices, indices);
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
    internal byte[] Vertices { get; }

    /// <summary>Trójkąty, po trzy numery wierzchołków.</summary>
    internal uint[] Indices { get; }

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

    int Count => Vertices.Length / VertexSize;

    Vector3 Point(int number) => MemoryMarshal.Read<Vector3>(
        Vertices.AsSpan(number * VertexSize));

    /// <summary>Wczytuje i sprawdza plik.</summary>
    /// <param name="path">Ścieżka pliku .model.</param>
    /// <exception cref="InvalidDataException">Plik jest zepsuty.</exception>
    public static Model Load(string path)
    {
        long length = new FileInfo(path).Length;
        long limit =
            HeaderSize + (long)MaxVertices * VertexSize + MaxIndices * 4L;
        Require(length >= HeaderSize && length <= limit, path);
        byte[] file = File.ReadAllBytes(path);
        uint Header(int number) => BinaryPrimitives.ReadUInt32LittleEndian(
            file.AsSpan(4 * number));
        (uint vertices, uint indices) = (Header(2), Header(3));
        Require(
            Header(0) == Magic && Header(1) == Version
            && vertices is > 0 and <= MaxVertices
            && indices is > 0 and <= MaxIndices && indices % 3 == 0
            && file.Length == HeaderSize + vertices * VertexSize
                + indices * 4L,
            path);

        int end = HeaderSize + (int)vertices * VertexSize;
        var model = new Model(
            file[HeaderSize..end],
            MemoryMarshal.Cast<byte, uint>(file.AsSpan(end)).ToArray());
        // Karta nie sprawdza numerów, więc zły czytałby cudzą pamięć.
        Require(Array.TrueForAll(model.Indices, i => i < vertices), path);
        for (int i = 0; i < vertices; i++)
        {
            Vector3 reach = Vector3.Abs(model.Point(i));
            // Warunek jest pozytywny, żeby NaN też odpadał.
            Require(
                reach.X <= Farthest && reach.Y <= Farthest
                    && reach.Z <= Farthest,
                path);
        }
        return model;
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
        if (!condition)
            throw new InvalidDataException(
                $"models/{Path.GetFileName(path)}: zepsuty plik modelu");
    }
}
