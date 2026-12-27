using System.Numerics;

namespace Kosmos;

/// <summary>
/// Płomienie wszystkich pracujących silników rakiety, opisane dla karty jak
/// struktura Flow w rocketspace.glsl. Jeden silnik to jeden opis, nawet gdy
/// ma dziewięć dysz.
/// </summary>
static class Flames
{
    /// <summary>Najwięcej silników naraz u wszystkich, jak MAX_FLOWS.
    /// </summary>
    public const int Most = 16;

    /// <summary>Najwięcej silników jednej rakiety.</summary>
    public const int MostPerShip = 7;

    /// <summary>Najwięcej dysz jednego silnika, jak FLOW_NOZZLES.</summary>
    public const int MostNozzles = 10;

    /// <summary>Długość jednego opisu w wektorach.</summary>
    public const int Size = 4 + MostNozzles / 2;

    // Dysza rakiety opisanej samym wyglądem, w promieniach kadłuba.
    const double PlainNozzle = 0.75;

    /// <summary>Cały ogień rakiety jako jedno źródło światła i dymu.
    /// </summary>
    /// <param name="Exit">Promień dyszy o polu wszystkich razem, m.</param>
    /// <param name="Length">Długość najdłuższego płomienia, m.</param>
    /// <param name="Color">Kolor światła, najjaśniejszy kanał do 1.</param>
    /// <param name="Smoke">Ile dymu daje kilogram paliwa; nafta = 1.</param>
    public readonly record struct Fire(
        float Exit, float Length, Vector3 Color, double Smoke);

    // Światło i dym różnych paliw, w kolejności FlameKind.
    static readonly Vector3[] Lights =
    [
        new(1, 0.45f, 0.15f), new(0.10f, 0.07f, 0.08f),
        new(1.6f, 0.95f, 0.45f), new(0.10f, 0.06f, 0.04f),
        new(0.01f, 0.03f, 0.05f),
    ];
    static readonly double[] Smokes = [0.8, 0.35, 3, 0.12, 0];

    /// <summary>Siła ognia rakiety, 0 do 1. Paliwo stałe pali się zawsze
    /// pełną.</summary>
    public static float Level(Craft craft) => craft.Steady ? 1
        : craft.Throttled ? (float)craft.Input.Throttle : 0;

    // Silniki, które palą, a gdy wszystkie milczą, to wszystkie. Rakieta
    // z samym wyglądem ma jeden silnik na naftę pośrodku.
    static IEnumerable<PlacedPart> EnginesOf(Craft craft)
    {
        Rocket rocket = craft.Rocket;
        return rocket.Engines.Length > 0 || rocket.Thrust <= 0
            ? rocket.Engines
                .Where(engine => !craft.Burning || craft.IsFiring(engine.Type))
                .Take(MostPerShip)
            :
            [
                new(0, "", new()
                {
                    Name = "", Kind = PartKind.Engine, Model = "", Mass = 0,
                    Thrust = rocket.Thrust,
                    Exit = rocket.Look.Radius * PlainNozzle,
                }, default, 0, 1, 1),
            ];
    }

    static Plume PlumeOf(PartType type, Craft craft)
    {
        Plume plume = Plume.From(
            type.Flame, type.Exit, type.Nozzles.Length, craft.Body,
            craft.Altitude);
        // Karta zna jedną siłę na rakietę, a obok paliwa stałego
        // sterowany silnik może palić słabiej; 0,35 jak w plume.glsl.
        return craft.Steady && !type.Solid
            ? plume with
            {
                Length = plume.Length * float.Lerp(
                    0.35f, 1, (float)craft.Input.Throttle),
            }
            : plume;
    }

    /// <summary>Podsumowuje ogień rakiety.</summary>
    public static Fire Sum(Craft craft)
    {
        double area = 0, smoke = 0, thrust = 0;
        float length = 0;
        Vector3 color = default;
        foreach (PartType type in EnginesOf(craft).Select(e => e.Type))
        {
            double own = type.Exit * type.Exit * type.Nozzles.Length;
            area += own;
            thrust += type.Thrust;
            smoke += type.Thrust * Smokes[(int)type.Flame];
            color += Lights[(int)type.Flame] * (float)own;
            length = Math.Max(length, PlumeOf(type, craft).Length);
        }
        return area <= 0
            ? new(0.1f, 1, default, 0)
            : new(
                (float)Math.Sqrt(area), length, color / (float)area,
                smoke / thrust);
    }

    /// <summary>Opisuje silniki rakiety.</summary>
    /// <param name="craft">Rakieta.</param>
    /// <param name="into">Miejsce na opisy, każdy po <see cref="Size"/>.
    /// </param>
    /// <returns>Ile silników opisano.</returns>
    public static int Describe(Craft craft, Span<Vector4> into)
    {
        int count = 0;
        foreach (PlacedPart engine in EnginesOf(craft))
        {
            if ((count + 1) * Size > into.Length) break;
            Describe(
                engine, PlumeOf(engine.Type, craft), craft.SwivelOf(engine).Lean,
                into.Slice(count++ * Size, Size));
        }
        return count;
    }

    // Dwie liczby od -0,5 do 0,5 w jednej, bo w opisie jest jedno miejsce.
    static float Packed(Vector2 swivel)
    {
        const float steps = 4096;
        static float Whole(float part) =>
            MathF.Round(Math.Clamp(part, -0.499f, 0.499f) * steps)
                + steps / 2;
        return Whole(swivel.X) * steps + Whole(swivel.Y);
    }

    static void Describe(
        PlacedPart engine, Plume plume, Vector2 swivel, Span<Vector4> into)
    {
        double[][] nozzles = engine.Type.Nozzles;
        (float sin, float cos) = MathF.SinCos(engine.Angle);
        float widest = 0;
        for (int i = 0; i < nozzles.Length; i++)
        {
            float x = (float)nozzles[i][0], z = (float)nozzles[i][2];
            widest = Math.Max(widest, MathF.Sqrt(x * x + z * z));
            (x, z) = (x * cos + z * sin, z * cos - x * sin);
            ref Vector4 pair = ref into[4 + i / 2];
            pair = i % 2 == 0 ? new(x, z, 0, 0) : pair with { Z = x, W = z };
        }
        Vector3 place =
            engine.Place + new Vector3(0, (float)nozzles[0][1], 0)
            - new Vector3(swivel.X, 0, swivel.Y) * engine.Type.Pivot;
        into[0] = new(place, nozzles.Length);
        into[1] = new(
            plume.Exit, plume.Radius, plume.Cell, plume.Length);
        into[2] = new(
            plume.Spread, plume.Shock, plume.Burning,
            (int)engine.Type.Flame);
        into[3] = new(
            plume.Exit * MathF.Sqrt(nozzles.Length), widest,
            engine.Number, Packed(swivel));
    }
}
