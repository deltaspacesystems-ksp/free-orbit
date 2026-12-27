using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Jedna dysza silnika.</summary>
/// <param name="Place">Miejsce, m, w układzie statku.</param>
/// <param name="Thrust">Pełny ciąg, N.</param>
/// <param name="Sine">Sinus największego wychylenia.</param>
/// <param name="Engine">Silnik, z którego jest; brak = rakieta bez części.
/// </param>
readonly record struct Nozzle(
    Vector3D Place, double Thrust, double Sine, PartType? Engine = null)
{
    /// <summary>Dysze silnika.</summary>
    /// <param name="engine">Silnik na swoim miejscu.</param>
    /// <param name="share">Jaką część swojego ciągu daje.</param>
    public static IEnumerable<Nozzle> Of(PlacedPart engine, double share)
    {
        PartType type = engine.Type;
        return type.Nozzles.Select(at => new Nozzle(
            From(engine.Place) + Turning.Rotate(
                engine.Rotation, new(at[0], at[1], at[2])),
            type.Thrust * share / type.Nozzles.Length, type.GimbalSine,
            type));
    }

    /// <summary>
    /// Wychylenie w bok, X i Z, najwyżej 1. Obrót wokół osi kadłuba daje
    /// skręcenie dysz w koło, więc jedna środkowa nim nie steruje.
    /// </summary>
    /// <param name="lean">
    /// Zadane: X i Z wspólne, Y skręcenie w koło.
    /// </param>
    public Vector3D Leaning(Vector3D lean)
    {
        double away = AwayFromAxis(Place);
        Vector3D whole = new Vector3D(lean.X, 0, lean.Z) + (away > 0
            ? new Vector3D(Place.Z, 0, -Place.X) * (lean.Y / away)
            : default);
        return whole / Math.Max(whole.Length, 1);
    }

    /// <summary>Kierunek ciągu przy takim wychyleniu.</summary>
    public Vector3D Push(Vector3D lean)
    {
        Vector3D aside = Leaning(lean) * Sine;
        return aside + new Vector3D(
            0, Math.Sqrt(1 - Dot(aside, aside)), 0);
    }

    /// <summary>Odległość od osi kadłuba, m.</summary>
    public static double AwayFromAxis(Vector3D place)
    {
        double away = Math.Sqrt(place.X * place.X + place.Z * place.Z);
        return away > 0.05 ? away : 0;
    }
}

/// <summary>
/// Blok dysz sterujących na burcie: może pchnąć w górę, w dół i na boki.
/// </summary>
/// <param name="Place">Miejsce, m, w układzie statku.</param>
/// <param name="Thrust">Ciąg jednej dyszy, N.</param>
/// <param name="Exhaust">Prędkość wylotowa gazów, m/s.</param>
readonly record struct JetBlock(
    Vector3D Place, double Thrust, double Exhaust)
{
    const double StandardGravity = 9.80665;     // m/s²

    /// <summary>Bloki części.</summary>
    public static IEnumerable<JetBlock> Of(PlacedPart part)
    {
        PartType type = part.Type;
        Vector3D place = From(part.Place)
            + new Vector3D(0, type.Length / 2, 0);
        double exhaust = type.JetIsp * StandardGravity;
        return !part.OnAxis
            ? [new(place, type.Jet, exhaust)]
            : new (int X, int Z)[] { (0, 1), (1, 0), (0, -1), (-1, 0) }
                .Select(way => new JetBlock(
                    place + new Vector3D(way.X, 0, way.Z) * type.Radius,
                    type.Jet, exhaust));
    }

    /// <summary>Siła bloku, N.</summary>
    /// <param name="wanted">
    /// Zadany moment na osiach statku, od -1 do 1.
    /// </param>
    /// <param name="center">Środek masy, m od podstawy.</param>
    public Vector3D Force(Vector3D wanted, double center)
    {
        double away = Nozzle.AwayFromAxis(Place);
        if (away == 0) return default;
        double x = Place.X / away, z = Place.Z / away;
        double along = wanted.Z * x - wanted.X * z;
        double around = wanted.Y
            - (wanted.X * x + wanted.Z * z) * Math.Sign(Place.Y - center);
        return new Vector3D(
            z * Math.Clamp(around, -1, 1), Math.Clamp(along, -1, 1),
            -x * Math.Clamp(around, -1, 1)) * Thrust;
    }
}
