using System.Numerics;
using System.Text.Json.Serialization;
using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>
/// Budynki wokół platformy, z pliku w <c>sites/</c>. Miejsce startu wskazuje
/// go polem <see cref="LaunchSite.Complex"/>.
/// </summary>
/// <example>
/// <code>
/// { "buildings": [
///   { "model": "wyrzutnia-duza" },
///   { "model": "droga", "east": 60, "north": -100,
///     "count": 5, "stepNorth": -100 }
/// ] }
/// </code>
/// </example>
public sealed record Site
{
    /// <summary>
    /// Nazwa pliku z <c>sites/</c> bez rozszerzenia <c>.plan</c>; brak =
    /// grunt z mapy ciała. Patrz <see cref="SitePlan"/>.
    /// </summary>
    public string? Plan { get; init; }

    /// <summary>Co stoi na gruncie.</summary>
    public required Building[] Buildings { get; init; }
}

/// <summary>Jeden budynek albo szereg takich samych.</summary>
public sealed record Building
{
    /// <summary>Nazwa pliku z <c>models/</c> bez rozszerzenia.</summary>
    public required string Model { get; init; }

    /// <summary>Miejsce na wschód od platformy, m.</summary>
    public double East { get; init; }

    /// <summary>Miejsce na północ od platformy, m.</summary>
    public double North { get; init; }

    /// <summary>Wysokość podstawy nad gruntem, m.</summary>
    public double Up { get; init; }

    /// <summary>
    /// Obrót w lewo, patrząc z góry, w stopniach. Przy 0 oś X modelu patrzy
    /// na wschód, a oś Z na południe.
    /// </summary>
    public double Turn { get; init; }

    /// <summary>Powiększenie; 0 = 1.</summary>
    public float Scale { get => field == 0 ? 1 : field; init; }

    /// <summary>Mnoży barwy modelu; brak = bez zmian.</summary>
    public Color? Tint { get; init; }

    /// <summary>Ile ich stoi w szeregu; 0 = 1.</summary>
    public int Count { get => Math.Max(field, 1); init; }

    /// <summary>Odstęp w szeregu na wschód, m.</summary>
    public double StepEast { get; init; }

    /// <summary>Odstęp w szeregu na północ, m.</summary>
    public double StepNorth { get; init; }
}

/// <summary>Budynek ustawiony na gruncie, w układzie ciała.</summary>
/// <param name="Model">Nazwa modelu.</param>
/// <param name="Place">Podstawa względem środka ciała, m.</param>
/// <param name="Along">Gdzie patrzy oś X modelu.</param>
/// <param name="Up">Gdzie patrzy oś Y modelu.</param>
/// <param name="Scale">Powiększenie.</param>
/// <param name="Tint">Mnożnik barw.</param>
/// <param name="Seed">Los dla zabrudzeń.</param>
readonly record struct StandingBuilding(
    string Model, Vector3D Place, Vector3D Along, Vector3D Up,
    float Scale, Vector3 Tint, float Seed)
{
    /// <summary>Stawia cały kosmodrom na gruncie.</summary>
    public static StandingBuilding[] Of(Body body, LaunchSite spot, Site site)
    {
        Vector3D pad = spot.Direction;
        Vector3D east = Cross(new(0, 0, -1), pad).Unit;
        Vector3D north = Cross(pad, east);
        return
        [
            .. site.Buildings.SelectMany(building =>
                Enumerable.Range(0, building.Count).Select(i =>
                    Stand(body, pad, east, north, building, i))),
        ];
    }

    static StandingBuilding Stand(
        Body body, Vector3D pad, Vector3D east, Vector3D north,
        Building building, int number)
    {
        double toEast = building.East + number * building.StepEast;
        double toNorth = building.North + number * building.StepNorth;
        Vector3D up =
            (pad * body.Radius + east * toEast + north * toNorth).Unit;
        (double sin, double cos) =
            Portable.SinCos(double.DegreesToRadians(building.Turn));
        Vector3D along = east * cos + north * sin;
        return new(
            building.Model.ToLowerInvariant(),
            up * (body.Radius + body.TerrainAt(up) + building.Up),
            (along - up * Dot(along, up)).Unit,
            up,
            building.Scale,
            building.Tint?.Linear ?? Vector3.One,
            (float)((toEast * 0.137 + toNorth * 0.071) % 7));
    }
}
