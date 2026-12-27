using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>
/// Płat na swoim miejscu: skrzydło, statecznik, lotka albo krata. Każdy czuje
/// własny opływ, więc z samych sił wychodzi i stateczność, i sterowanie.
/// </summary>
/// <param name="Part">Część, z której jest.</param>
/// <param name="Place">Gdzie ciągnie, m, w układzie statku.</param>
/// <param name="Normal">Kierunek w poprzek płata, długości 1.</param>
/// <param name="Outward">Wzdłuż wysięgu, od kadłuba, długości 1.</param>
/// <param name="Area">Skuteczne pole, m².</param>
/// <param name="Slope">Przyrost siły nośnej z kątem, 1/rad.</param>
/// <param name="Aspect">Wydłużenie: smukłe skrzydło ma mały opór.</param>
/// <param name="Chord">Średnia cięciwa, m.</param>
/// <param name="Reach">
/// O ile radianów zmienia kąt natarcia pełne wychylenie; 0 = nieruchomy.
/// </param>
readonly record struct AirSurface(
    PlacedPart Part, Vector3D Place, Vector3D Normal, Vector3D Outward,
    double Area, double Slope, double Aspect, double Chord, double Reach)
{
    // Opór tarcia płata i kraty, która stoi w poprzek przepływu.
    const double SkinDrag = 0.009, GridDrag = 0.22;

    // Sprawność rozkładu siły wzdłuż prawdziwego skrzydła.
    const double Efficiency = 0.8;

    // Po przeciągnięciu płat działa jak zwykła płaska płyta.
    const double PlateForce = 1.8;

    // Przeciągnięcie trwa przez tyle radianów.
    const double StallWidth = 0.14;

    static readonly Vector3D Ahead = new(0, 1, 0);

    /// <summary>Płat z danych części.</summary>
    public static AirSurface Of(PlacedPart part)
    {
        PartType type = part.Type;
        double span = Math.Max(type.FinSpan, 0.05), area = type.WingArea;
        // Przy kadłubie opływ przyspiesza (wzór Barrowmana).
        double hull = Math.Sqrt(
            part.Place.X * part.Place.X + part.Place.Z * part.Place.Z);
        // Kadłub odbija skrzydło jak lustro, stąd podwojony wysięg.
        double aspect = 2 * span * span / area;
        Vector3D Turned(double x, double y, double z) =>
            Turning.Rotate(part.Rotation, new(x, y, z));
        return new(
            part,
            From(part.Place) + Turned(0, type.LiftAt[0], type.LiftAt[1]),
            Turned(1, 0, 0),
            Turned(0, 0, 1),
            area * (1 + hull / (hull + span)),
            // Wzór Helmbolda dla skrzydeł o dowolnym wydłużeniu.
            type.Grid ? 3 : Math.Tau * aspect
                / (2 + Math.Sqrt(4 + aspect * aspect)),
            aspect,
            type.Grid ? 0 : area / span,
            double.DegreesToRadians(type.Deflection) * Share(type.Flap));
    }

    // Klapa na ćwiartce cięciwy daje ponad połowę tego, co obrót całości.
    static double Share(double flap) => flap <= 0 ? 0
        : Math.Min(1.25 * Math.Sqrt(flap), 1);

    /// <summary>Siła powietrza, N, w układzie statku.</summary>
    /// <param name="flow">Prędkość tego miejsca względem powietrza, m/s.
    /// </param>
    /// <param name="bent">Wychylenie, -1 do 1.</param>
    /// <param name="air">Powietrze wokół statku.</param>
    public Vector3D Force(Vector3D flow, double bent, in Air air)
    {
        // Wzdłuż skrzydła powietrze tylko się ślizga.
        flow -= Outward * Dot(flow, Outward);
        double speed = flow.Length;
        if (speed < 1e-3) return default;
        Vector3D way = flow / speed;
        (double sin, double cos) = Portable.SinCos(bent * Reach);
        Vector3D normal = Normal * cos + Ahead * sin;
        double sine = Math.Clamp(Dot(way, normal), -1, 1);
        double attack = Portable.Asin(sine);
        double level = Math.Sqrt(1 - sine * sine);

        // Powyżej dźwięku obowiązuje wzór Ackereta, 4 / √(M² - 1).
        double mach = speed / air.SoundSpeed;
        double fast = Math.Sqrt(Math.Max(mach * mach - 1, 1e-6));
        double slope = Math.Min(Slope, 4 / fast);
        // Krótkie płaty i kraty przeciągają później.
        double starts = Part.Type.Grid ? 0.55
            : Math.Min(0.24 + 0.2 / Aspect, 0.5);
        double stalled = Math.Clamp(
            (Math.Abs(attack) - starts) / StallWidth, 0, 1);
        double lift = slope * attack;
        // Poniżej dźwięku opór rodzą wiry na końcach, a wyżej fale.
        double drag = lift * lift * Portable.Lerp(
            1 / (Math.PI * Efficiency * Aspect), 1 / slope,
            Math.Clamp((mach - 0.8) / 0.4, 0, 1));
        double plate = PlateForce * sine;
        lift = Portable.Lerp(lift, plate * level, stalled);
        drag = Portable.Lerp(drag, plate * sine, stalled)
            + (Part.Type.Grid ? GridDrag : SkinDrag);

        Vector3D across = level > 1e-6
            ? (normal - way * sine) / level : default;
        double push = 0.5 * air.Density * speed * speed * Area;
        return across * (-push * lift) - way * (push * drag);
    }

    /// <summary>Gdzie ciągnie przy tej prędkości: powyżej dźwięku środek
    /// ucieka do połowy cięciwy.</summary>
    public Vector3D PlaceAt(double mach) => Place
        - Ahead * (0.25 * Chord * Math.Clamp((mach - 0.8) / 0.4, 0, 1));
}
