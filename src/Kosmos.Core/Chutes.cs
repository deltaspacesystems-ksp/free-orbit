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
    const int CanopyVertices = Canopy.Points + Lines * 2 * LineSides;
    const float LineRadius = 0.02f;     // m
    const float Farthest = 100;         // m, dalej tkanina nie sięga

    const uint Cloth = 16;              // FABRIC w materials.glsl
    static readonly uint
        White  = Paint(0.88f, 0.86f, 0.80f),
        Orange = Paint(0.70f, 0.09f, 0.013f),
        Cord   = Paint(0.69f, 0.67f, 0.60f);

    // Wierzchołek jak ModelVertex w models.glsl.
    [StructLayout(LayoutKind.Sequential)]
    struct Vertex
    {
        public Vector3 Point;
        public short NormalX, NormalY;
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
        var around = new Canopy.Surroundings(
            FlowAt(craft, part),
            (up * (-craft.Body.Mu / (far * far))).ToSingle(),
            (float)craft.AirDensity,
            (float)(craft.Height + Vector3D.Dot(hook, up)),
            (float)craft.Filled);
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
        ReadOnlySpan<Vector3> places = canopy.Places;
        into[0] = Point(places[0], places[0], default, White);
        for (int ring = 1; ring <= Canopy.Rings; ring++)
            for (int gore = 0; gore < Canopy.Gores; gore++)
            {
                int here = Canopy.At(ring, gore);
                Vector3 down =
                    places[Canopy.At(Math.Min(ring + 1, Canopy.Rings), gore)]
                    - places[Canopy.At(ring - 1, gore)];
                Vector3 around = places[Canopy.At(ring, gore + 1)]
                    - places[Canopy.At(ring, gore - 1)];
                into[here] = Point(
                    places[here], Vector3.Cross(down, around),
                    new(gore, ring), gore / 2 % 2 == 0 ? Orange : White);
            }
        for (int i = 0; i < Lines; i++)
            SewLine(
                places[Canopy.At(Canopy.Rings, i * Canopy.LineEvery)],
                into.Slice(
                    Canopy.Points + i * 2 * LineSides, 2 * LineSides));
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
            into[2 * i] = Point(aside * LineRadius, aside, default, Cord);
            into[2 * i + 1] =
                Point(end + aside * LineRadius, aside, default, Cord);
        }
    }

    static Vertex Point(
        Vector3 point, Vector3 normal, Vector2 place, uint color)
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
            Material = Cloth,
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
            for (int ring = 0; ring < Canopy.Rings; ring++)
                for (int gore = 0; gore < Canopy.Gores; gore++)
                {
                    int a = start + Canopy.At(ring, gore);
                    int b = start + Canopy.At(ring + 1, gore);
                    int c = start + Canopy.At(ring + 1, gore + 1);
                    int d = start + Canopy.At(ring, gore + 1);
                    Face(a, b, c);
                    if (ring > 0) Face(a, c, d);
                }
            for (int i = 0; i < Lines * LineSides; i++)
            {
                int first = start + Canopy.Points + 2 * i;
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
