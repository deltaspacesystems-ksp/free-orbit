using System.Numerics;

namespace Kosmos;

/// <summary>
/// Trójkąty modelu ułożone w drzewo pudełek, żeby najbliższe miejsce na
/// nim znaleźć bez przeglądania wszystkich.
/// </summary>
sealed class MeshTree
{
    const int LeafSize = 6;             // trójkąty

    // Liść ma Count > 0 i trójkąty od First; inaczej dzieci to First
    // i First + 1.
    readonly record struct Node(
        Vector3 Low, Vector3 High, int First, int Count);

    readonly record struct Triangle(Vector3 A, Vector3 B, Vector3 C)
    {
        public Vector3 Low => Vector3.Min(Vector3.Min(A, B), C);
        public Vector3 High => Vector3.Max(Vector3.Max(A, B), C);
    }

    readonly Triangle[] triangles;
    readonly List<Node> nodes = [default];

    /// <param name="corners">Wierzchołki, po trzy na trójkąt.</param>
    public MeshTree(Vector3[] corners)
    {
        triangles =
        [
            .. corners.Chunk(3).Select(c => new Triangle(c[0], c[1], c[2])),
        ];
        Build(0, 0, triangles.Length);
    }

    void Build(int node, int first, int count)
    {
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        for (int i = first; i < first + count; i++)
        {
            low = Vector3.Min(low, triangles[i].Low);
            high = Vector3.Max(high, triangles[i].High);
        }
        if (count <= LeafSize)
        {
            nodes[node] = new(low, high, first, count);
            return;
        }
        Vector3 size = high - low;
        int axis = size.X >= size.Y && size.X >= size.Z ? 0
            : size.Y >= size.Z ? 1 : 2;
        // Sortowanie nie zachowuje kolejności równych, ale na każdym
        // systemie robi to tak samo, bo jest częścią gry.
        Array.Sort(
            triangles, first, count,
            Comparer<Triangle>.Create((a, b) =>
                (a.Low[axis] + a.High[axis])
                    .CompareTo(b.Low[axis] + b.High[axis])));
        int children = nodes.Count, half = count / 2;
        nodes.Add(default);
        nodes.Add(default);
        nodes[node] = new(low, high, children, 0);
        Build(children, first, half);
        Build(children + 1, first + half, count - half);
    }

    /// <summary>Najbliższe miejsce na modelu.</summary>
    /// <param name="from">Punkt w układzie modelu, m.</param>
    /// <param name="reach">Dalej nie szuka, m.</param>
    /// <returns>Miejsce; null = nic nie ma w zasięgu.</returns>
    public Vector3D? Nearest(Vector3D from, double reach)
    {
        double least = reach * reach;
        Vector3D? found = null;
        Search(0, from, ref least, ref found);
        return found;
    }

    void Search(
        int number, Vector3D from, ref double least, ref Vector3D? found)
    {
        Node node = nodes[number];
        if (Away(node, from) >= least) return;
        if (node.Count == 0)
        {
            // Najpierw bliższe, bo wtedy dalsze zwykle odpada od razu.
            bool swap = Away(nodes[node.First + 1], from)
                < Away(nodes[node.First], from);
            Search(node.First + (swap ? 1 : 0), from, ref least, ref found);
            Search(node.First + (swap ? 0 : 1), from, ref least, ref found);
            return;
        }
        for (int i = node.First; i < node.First + node.Count; i++)
        {
            Vector3D spot = Nearest(triangles[i], from), gap = spot - from;
            double squared = Vector3D.Dot(gap, gap);
            if (squared < least) (least, found) = (squared, spot);
        }
    }

    // Kwadrat odległości od pudełka.
    static double Away(in Node node, Vector3D p)
    {
        static double Gap(double at, double low, double high) =>
            Math.Max(Math.Max(low - at, at - high), 0);
        double x = Gap(p.X, node.Low.X, node.High.X);
        double y = Gap(p.Y, node.Low.Y, node.High.Y);
        double z = Gap(p.Z, node.Low.Z, node.High.Z);
        return x * x + y * y + z * z;
    }

    // Trójkąt dzieli przestrzeń na obszary wierzchołków, boków i wnętrza;
    // znaki iloczynów mówią, w którym leży punkt.
    static Vector3D Nearest(in Triangle triangle, Vector3D p)
    {
        Vector3D a = Vector3D.From(triangle.A);
        Vector3D ab = Vector3D.From(triangle.B) - a;
        Vector3D ac = Vector3D.From(triangle.C) - a;
        Vector3D ap = p - a, bp = ap - ab, cp = ap - ac;
        double d1 = Vector3D.Dot(ab, ap), d2 = Vector3D.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0) return a;
        double d3 = Vector3D.Dot(ab, bp), d4 = Vector3D.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3) return a + ab;
        double nearAb = d1 * d4 - d3 * d2;
        if (nearAb <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
        double d5 = Vector3D.Dot(ab, cp), d6 = Vector3D.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6) return a + ac;
        double nearAc = d5 * d2 - d1 * d6;
        if (nearAc <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
        double nearBc = d3 * d6 - d5 * d4;
        if (nearBc <= 0 && d4 >= d3 && d5 >= d6)
            return a + ab + (ac - ab) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
        double whole = 1 / (nearBc + nearAc + nearAb);
        return a + ab * (nearAc * whole) + ac * (nearAb * whole);
    }
}
