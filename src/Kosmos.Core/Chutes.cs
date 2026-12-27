using System.Numerics;
using System.Runtime.InteropServices;

namespace Kosmos;

/// <summary>
/// Otwarte spadochrony: liczy ich tkaninę i zamienia ją na siatki dla karty.
/// </summary>
sealed class Chutes
{
    /// <summary>Najwięcej otwartych pojemników naraz; reszta ma gotowy
    /// model.</summary>
    public const int Most = 4;

    /// <summary>Najwięcej czasz w jednym.</summary>
    public const int MostCanopies = 4;

    /// <summary>Bajty wierzchołków jednego pojemnika.</summary>
    public const int Bytes =
        MostCanopies * CanopyVertices * Model.VertexSize;

    const int Lines = Canopy.Gores / Canopy.LineEvery;
    const int LineSides = 3;
    // Obraz jest gęstszy niż obliczenia: klin wybrzusza się między szwami.
    const int Across = 4, Down = 2;
    const int Columns = Canopy.Gores * Across + 1;
    const int Rows = Canopy.Rings * Down;   // bez otworu w szczycie
    const int ClothVertices = Columns * Rows;
    const int CanopyVertices = ClothVertices + Lines * 2 * LineSides;
    const float LineRadius = 0.02f;     // m
    const float Farthest = 100;         // m, dalej tkanina nie sięga

    const uint Cloth = 22;              // CANOPY w materials.glsl
    static readonly uint
        White = Paint(0.80f, 0.78f, 0.72f),
        Cord  = Paint(0.62f, 0.60f, 0.54f);

    // Shader poznaje linkę po ujemnym miejscu na tkaninie.
    static readonly Vector2 OnCord = new(0, -1);

    // Wierzchołek jak ModelVertex w models.glsl.
    [StructLayout(LayoutKind.Sequential)]
    struct Vertex
    {
        public Vector3 Point;
        public short NormalX, NormalY;
        // Bit 31 materiału jest zerem, więc obie osie są w metrach.
        public Vector2 Place;
        public uint Color, Material;
    }

    // Jeden otwarty pojemnik.
    sealed class Pack
    {
        public int Craft, Part;
        public Canopy[] Canopies = [];
        public readonly byte[] Vertices = new byte[Bytes];
    }

    readonly Pack?[] packs = new Pack?[Most];

    /// <summary>Siatki, które trzeba wgrać na kartę razem z modelami.
    /// </summary>
    public Model[] Models { get; } =
        [.. Enumerable.Range(0, Most).Select(_ => EmptyModel())];

    /// <summary>Wierzchołki tej części albo null, gdy nie ma tkaniny.
    /// </summary>
    /// <param name="craft">Statek.</param>
    /// <param name="part">Spadochron.</param>
    /// <param name="slot">Numer w <see cref="Models"/>.</param>
    public byte[]? VerticesOf(Craft craft, PlacedPart part, out int slot)
    {
        slot = Array.FindIndex(
            packs, p => p?.Craft == craft.Id && p.Part == part.Number);
        return slot < 0 ? null : packs[slot]!.Vertices;
    }

    /// <summary>Zaczep czasz w układzie statku, m.</summary>
    public static Vector3D HookOf(PlacedPart part) =>
        Vector3D.From(part.Place) + new Vector3D(0, part.Type.Length, 0);

    /// <summary>Przesuwa wszystkie czasze w czasie.</summary>
    /// <param name="world">Świat po takcie.</param>
    /// <param name="seconds">Czas od poprzedniej klatki.</param>
    public void Update(World world, float seconds)
    {
        (Craft Craft, PlacedPart Part)[] open =
        [
            .. world.Crafts
                .Where(craft => craft.Input.Switches != 0 && !craft.Crashed)
                .SelectMany(craft => craft.Rocket.Placed
                    .Where(part =>
                        part.Type.OpenDrag > 0 && craft.IsOn(part))
                    .Select(part => (craft, part))),
        ];
        for (int i = 0; i < Most; i++)
            if (packs[i] is { } old && !open.Any(o =>
                o.Craft.Id == old.Craft && o.Part.Number == old.Part))
                packs[i] = null;
        foreach (var (craft, part) in open)
        {
            if (VerticesOf(craft, part, out int slot) == null)
            {
                slot = Array.IndexOf(packs, null);
                // Bez powietrza czasza nie ma się o co rozwinąć.
                if (slot < 0 || craft.DynamicPressure < 1) continue;
                packs[slot] = Unpack(craft, part);
            }
            Move(packs[slot]!, craft, part, seconds);
        }
    }

    static Vector3 FlowAt(Craft craft, PlacedPart part) =>
        craft.AirVelocityAt(HookOf(part)).ToSingle();

    static Pack Unpack(Craft craft, PlacedPart part)
    {
        PartType type = part.Type;
        Vector3 flow = FlowAt(craft, part);
        Vector3 along = Vector3.Normalize(flow);
        Vector3 side = Vector3.Normalize(Vector3.Cross(
            along,
            MathF.Abs(along.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        Vector3 other = Vector3.Cross(along, side);
        Canopy Thrown(int number)
        {
            // Nie po równo, żeby czasze nie ruszały się jak lustra.
            float turn = MathF.Tau * (number + 0.1f * (number & 1))
                / type.Canopies;
            return new(
                (float)type.CanopyDiameter, flow,
                side * MathF.Cos(turn) + other * MathF.Sin(turn));
        }
        return new()
        {
            Craft    = craft.Id,
            Part     = part.Number,
            Canopies = [.. Enumerable.Range(0, type.Canopies).Select(Thrown)],
        };
    }

    static void Move(Pack pack, Craft craft, PlacedPart part, float seconds)
    {
        Vector3D up = craft.Position.Unit;
        double far = craft.Position.Length;
        Vector3D hook = Turning.Rotate(craft.Rotation, HookOf(part));
        // Tuż przy ziemi wiatr jest dużo słabszy.
        const float calm = 0.15f;
        var around = new Canopy.Surroundings(
            FlowAt(craft, part) * (craft.Landed ? calm : 1),
            (up * (-craft.Body.Mu / (far * far))).ToSingle(),
            (float)craft.AirDensity,
            (float)(craft.Height + Vector3D.Dot(hook, up)),
            (float)craft.Filled, craft.Landed);
        Vector3[] middles =
            [.. pack.Canopies.Select(canopy => canopy.Middle)];
        for (int i = 0; i < middles.Length; i++)
            pack.Canopies[i].Move(
                around, [.. middles[..i], .. middles[(i + 1)..]], seconds);

        Span<Vertex> vertices =
            MemoryMarshal.Cast<byte, Vertex>(pack.Vertices.AsSpan());
        for (int i = 0; i < pack.Canopies.Length; i++)
            Sew(pack.Canopies[i], vertices.Slice(
                i * CanopyVertices, CanopyVertices));
    }

    // Wierzchołki jednej czaszy i jej linek.
    static void Sew(Canopy canopy, Span<Vertex> into)
    {
        Span<Vector3> seams =
            stackalloc Vector3[(Rows + 1) * Canopy.Gores];
        for (int row = 0; row <= Rows; row++)
            for (int gore = 0; gore < Canopy.Gores; gore++)
                seams[row * Canopy.Gores + gore] =
                    SeamAt(canopy.Places, row, gore);

        Span<Vector3> cloth = stackalloc Vector3[ClothVertices];
        float spacing = canopy.Radius / Rows;
        for (int row = 1; row <= Rows; row++)
            for (int column = 0; column < Columns; column++)
                cloth[ClothAt(row, column)] =
                    ClothPoint(seams, row, column, spacing);

        // Promień w decymetrach, jak podział na płyty w innych modelach.
        uint material = Cloth
            | (uint)Math.Clamp(canopy.Radius * 10, 1, 255) << 8;
        for (int row = 1; row <= Rows; row++)
            for (int column = 0; column < Columns; column++)
            {
                int here = ClothAt(row, column);
                Vector3 down = cloth[ClothAt(Math.Min(row + 1, Rows), column)]
                    - cloth[ClothAt(Math.Max(row - 1, 1), column)];
                Vector3 around = cloth[ClothAt(row, column + 1)]
                    - cloth[ClothAt(row, column - 1)];
                into[here] = Point(
                    cloth[here], Vector3.Cross(down, around),
                    new((float)column / Across, row * spacing), White,
                    material);
            }
        for (int i = 0; i < Lines; i++)
            SewLine(
                canopy.Places[Canopy.At(Canopy.Rings, i * Canopy.LineEvery)],
                into.Slice(ClothVertices + i * 2 * LineSides, 2 * LineSides));
    }

    // Numer w siatce obrazu; ostatnia kolumna leży na pierwszej.
    static int ClothAt(int row, int column)
    {
        if (column < 0) column += Columns - 1;
        else if (column >= Columns) column -= Columns - 1;
        return (row - 1) * Columns + column;
    }

    // Szew między klinami, wygładzony krzywą Catmulla-Roma.
    static Vector3 SeamAt(ReadOnlySpan<Vector3> places, int row, int gore)
    {
        int ring = Math.Min(row / Down, Canopy.Rings - 1);
        float part = (float)row / Down - ring;
        // Za szczytem szew biegnie dalej po drugiej stronie.
        Vector3 before = ring == 0
            ? places[Canopy.At(1, (gore + Canopy.Gores / 2) % Canopy.Gores)]
            : places[Canopy.At(ring - 1, gore)];
        Vector3 one = places[Canopy.At(ring, gore)];
        Vector3 two = places[Canopy.At(ring + 1, gore)];
        Vector3 after = ring + 2 <= Canopy.Rings
            ? places[Canopy.At(ring + 2, gore)] : 2 * two - one;
        return 0.5f * (2 * one + part * (two - before
            + part * (2 * before - 5 * one + 4 * two - after
                + part * (3 * (one - two) + after - before))));
    }

    // Szwy są bliżej siebie niż szerokość klina, więc nadmiar tkaniny
    // powietrze wypycha łukiem na zewnątrz.
    static Vector3 ClothPoint(
        ReadOnlySpan<Vector3> seams, int row, int column, float spacing)
    {
        int gore = column / Across % Canopy.Gores;
        int next = (gore + 1) % Canopy.Gores;
        float part = (float)(column % Across) / Across;
        int here = row * Canopy.Gores, above = here - Canopy.Gores;
        Vector3 one = seams[here + gore], two = seams[here + next];
        Vector3 flat = Vector3.Lerp(one, two, part);
        Vector3 outward = Vector3.Cross(
            one + two - seams[above + gore] - seams[above + next],
            two - one);
        float size = outward.Length();
        if (part == 0 || size < 1e-6f) return flat;
        float chord = Vector3.Distance(one, two);
        float width = MathF.Tau * row * spacing / Canopy.Gores;
        float sag = MathF.Min(
            MathF.Sqrt(0.375f * chord * MathF.Max(width - chord, 0)),
            0.3f * chord);
        return flat + outward / size * (sag * 4 * part * (1 - part));
    }

    // Linka od zaczepu do brzegu: trójkątny pręt.
    static void SewLine(Vector3 end, Span<Vertex> into)
    {
        Vector3 side = Vector3.Normalize(
            Vector3.Cross(end, new(0.3f, 0.5f, 0.8f)));
        Vector3 other = Vector3.Normalize(Vector3.Cross(end, side));
        for (int i = 0; i < LineSides; i++)
        {
            float turn = MathF.Tau * i / LineSides;
            Vector3 aside = side * MathF.Cos(turn) + other * MathF.Sin(turn);
            into[2 * i] = Point(aside * LineRadius, aside, OnCord, Cord, Cloth);
            into[2 * i + 1] = Point(
                end + aside * LineRadius, aside, OnCord, Cord, Cloth);
        }
    }

    static Vertex Point(
        Vector3 point, Vector3 normal, Vector2 place, uint color,
        uint material)
    {
        // Zepsuta liczba nie może trafić na kartę.
        if (!(point.LengthSquared() < Farthest * Farthest)) point = default;
        // Ośmiościan, jak unpackNormal w models.glsl.
        float size = Math.Abs(normal.X) + Math.Abs(normal.Y)
            + Math.Abs(normal.Z);
        normal = size > 1e-9f ? normal / size : Vector3.UnitZ;
        (float x, float y) = (normal.X, normal.Y);
        if (normal.Z < 0)
            (x, y) = (
                (1 - Math.Abs(y)) * (x < 0 ? -1 : 1),
                (1 - Math.Abs(x)) * (y < 0 ? -1 : 1));
        return new()
        {
            Point    = point,
            NormalX  = (short)(x * short.MaxValue),
            NormalY  = (short)(y * short.MaxValue),
            Place    = place,
            Color    = color,
            Material = material,
        };
    }

    // Barwa liniowa zapisana jak w bryla.py, w pierwiastkach.
    static uint Paint(float red, float green, float blue)
    {
        static uint Channel(float value) => (uint)(MathF.Sqrt(value) * 255);
        return Channel(red) | Channel(green) << 8 | Channel(blue) << 16
            | 0xFF00_0000;
    }

    static Model EmptyModel()
    {
        var indices = new List<uint>();
        void Face(int a, int b, int c) =>
            indices.AddRange([(uint)a, (uint)b, (uint)c]);
        for (int canopy = 0; canopy < MostCanopies; canopy++)
        {
            int start = canopy * CanopyVertices;
            for (int row = 1; row < Rows; row++)
                for (int column = 0; column < Columns - 1; column++)
                {
                    int a = start + ClothAt(row, column);
                    int b = start + ClothAt(row + 1, column);
                    Face(a, b, b + 1);
                    Face(a, b + 1, a + 1);
                }
            for (int i = 0; i < Lines * LineSides; i++)
            {
                int first = start + ClothVertices + 2 * i;
                int next = i % LineSides == LineSides - 1
                    ? first - 2 * (LineSides - 1) : first + 2;
                Face(first, first + 1, next);
                Face(next, first + 1, next + 1);
            }
        }
        return Model.Moving(
            MostCanopies * CanopyVertices, [.. indices], Farthest);
    }
}
