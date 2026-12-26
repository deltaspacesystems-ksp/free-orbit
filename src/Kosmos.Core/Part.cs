using System.Numerics;
using System.Text.Json.Serialization;

namespace Kosmos;

/// <summary>Rodzaj części; mówi, co pokazuje jej menu.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PartKind>))]
public enum PartKind
{
    /// <summary>Kapsuła z załogą.</summary>
    Capsule,
    /// <summary>Komputer bez załogi.</summary>
    Probe,
    /// <summary>Zbiornik.</summary>
    Tank,
    /// <summary>Silnik na paliwo ciekłe.</summary>
    Engine,
    /// <summary>Silnik na paliwo stałe, razem z paliwem.</summary>
    Booster,
    /// <summary>Rozdzielacz członów albo adapter.</summary>
    Coupler,
    /// <summary>Osłona ładunku albo nos.</summary>
    Nose,
    /// <summary>Kratownica, rama albo moduł.</summary>
    Structure,
    /// <summary>Skrzydło, statecznik albo lotka.</summary>
    Wing,
    /// <summary>Panel słoneczny.</summary>
    Solar,
    /// <summary>Akumulator albo ogniwo.</summary>
    Battery,
    /// <summary>Antena.</summary>
    Antenna,
    /// <summary>Silniczki sterujące.</summary>
    Thruster,
    /// <summary>Spadochron.</summary>
    Parachute,
    /// <summary>Noga albo koło.</summary>
    Leg,
    /// <summary>Osłona cieplna.</summary>
    Shield,
    /// <summary>Przyrząd naukowy.</summary>
    Science,
}

/// <summary>
/// Część z pliku w <c>parts/</c>. Długości w metrach, masy w kilogramach.
/// </summary>
/// <example>
/// <code>
/// { "name": "Zbiornik 3,7 m", "kind": "Tank", "model": "zbiornik-37",
///   "length": 12, "radius": 1.85, "mass": 5200, "fuel": 128000 }
/// </code>
/// </example>
public sealed record PartType
{
    /// <summary>Nazwa na ekranie.</summary>
    public required string Name { get; init; }

    /// <summary>Jedno zdanie do menu części.</summary>
    public string About { get => field ?? ""; init; } = "";

    /// <summary>Rodzaj.</summary>
    public required PartKind Kind { get; init; }

    /// <summary>Nazwa pliku w <c>models/</c> bez ".model".</summary>
    public required string Model { get; init; }

    /// <summary>Model po włączeniu, na przykład rozłożony panel.</summary>
    public string? OpenModel { get; init; }

    /// <summary>O ile wyżej staje następna część w stosie.</summary>
    public double Length { get; init; }

    /// <summary>Promień kadłuba; 0 = część przyczepiona z boku.</summary>
    public double Radius { get; init; }

    /// <summary>Masa bez paliwa.</summary>
    public required double Mass { get; init; }

    /// <summary>Masa paliwa.</summary>
    public double Fuel { get; init; }

    /// <summary>Ciąg, N.</summary>
    public double Thrust { get; init; }

    /// <summary>Impuls właściwy, s.</summary>
    public double Isp { get; init; }

    /// <summary>Promień wylotu jednej dyszy.</summary>
    public double Exit { get; init; }

    /// <summary>
    /// Środki wylotów dysz w układzie części, każdy jako [x, y, z]; bez tego
    /// pola jedna dysza u podstawy.
    /// </summary>
    public double[][] Nozzles
    {
        get => field is { Length: > 0 } ? field : [[0, 0, 0]];
        init;
    }

    /// <summary>
    /// O ile stopni wychyla się dysza; bez tego pola 5 u silnika na paliwo
    /// ciekłe i 0 u reszty.
    /// </summary>
    public double? Gimbal { get; init; }

    /// <summary>Wysokość przegubu dyszy nad jej wylotem, m.</summary>
    [JsonIgnore]
    internal float Pivot => (float)(0.7 * Length);

    /// <summary>Sinus tego kąta.</summary>
    [JsonIgnore]
    internal double GimbalSine => Portable.Sin(double.DegreesToRadians(
        Gimbal ?? (Kind == PartKind.Engine ? 5 : 0)));

    /// <summary>Paliwo, od którego zależy wygląd płomienia.</summary>
    public FlameKind Flame { get; init; }

    /// <summary>Pojemność akumulatora, kJ.</summary>
    public double Charge { get; init; }

    /// <summary>
    /// Napięcie znamionowe, V; 0 = 28,8, czyli osiem ogniw litowych po
    /// kolei.
    /// </summary>
    public double Volts { get => field == 0 ? 28.8 : field; init; }

    /// <summary>
    /// Moc źródła, W; panelu w pełnym słońcu przy Ziemi. Ujemna = pobór:
    /// silnika przy pełnym ciągu, silniczków przy pełnym sterze.
    /// </summary>
    public double Power { get; init; }

    /// <summary>
    /// Paliwo zużywane na prąd, kg/kWh; 0 = źródło go nie potrzebuje.
    /// </summary>
    public double FuelRate { get; init; }

    /// <summary>
    /// Po ilu latach źródło izotopowe słabnie o połowę; 0 = nie słabnie.
    /// </summary>
    public double HalfLife { get; init; }

    /// <summary>Pole płata, m².</summary>
    public double WingArea { get; init; }

    /// <summary>Wysięg statecznika od kadłuba.</summary>
    public double FinSpan { get; init; }

    // Współczynnik oporu okrągłej czaszy względem pola tkaniny.
    const double CanopyDrag = 0.75;

    /// <summary>Opór po otwarciu, Cd razy pole czaszy, m².</summary>
    public double OpenDrag { get; init; }

    /// <summary>Na ile czasz jest podzielony; bez tego pola jedna.</summary>
    public int Canopies { get => Math.Max(field, 1); init; }

    /// <summary>Średnica rozłożonej tkaniny jednej czaszy, m.</summary>
    [JsonIgnore]
    internal double CanopyDiameter => Math.Sqrt(
        OpenDrag / CanopyDrag / Canopies * 4 / Math.PI);

    /// <summary>Czy to silnik na paliwo stałe: bez regulacji i bez
    /// wyłącznika.</summary>
    [JsonIgnore]
    public bool Solid => Kind == PartKind.Booster && Fuel > 0 && Thrust > 0;

    /// <summary>Temperatura, którą wytrzymuje, K; 0 = 1500.</summary>
    public double HeatLimit { get => field == 0 ? 1500 : field; init; }
}

/// <summary>Wiersz listy <c>parts</c> w pliku rakiety.</summary>
public sealed record PartEntry
{
    /// <summary>Nazwa pliku w <c>parts/</c> bez ".json".</summary>
    public required string Part { get; init; }

    /// <summary>Ile sztuk, równo wokół osi; 0 znaczy jedną.</summary>
    public int Copies { get; init; }

    /// <summary>Odległość od osi, m.</summary>
    public double Ring { get; init; }

    /// <summary>Obrót wokół osi, stopnie.</summary>
    public double Turn { get; init; }

    /// <summary>
    /// Wysokość nad podstawą poprzedniej części stosu, m. Taka część wisi
    /// z boku i nie podnosi stosu; bez tego pola staje na nim.
    /// </summary>
    public double? Up { get; init; }

    /// <summary>
    /// Ograniczenie ciągu, 0,05 do 1; bez tego pola pełny. Ustawia się je
    /// tylko tu, przed lotem: słabszy silnik pali się dłużej.
    /// </summary>
    public double? Limit { get; init; }

    /// <summary>
    /// Człon, z którym odpada: 1 = pierwszy, 0 = nigdy. Bez tego pola ten
    /// sam co w poprzednim wierszu.
    /// </summary>
    public int? Stage { get; init; }
}

/// <summary>Część na swoim miejscu w rakiecie.</summary>
/// <param name="Number">Numer w całej rakiecie, stały po odrzuceniu.</param>
/// <param name="Id">Nazwa pliku części.</param>
/// <param name="Type">Dane części.</param>
/// <param name="Place">Miejsce nad podstawą rakiety, m.</param>
/// <param name="Angle">Obrót wokół osi rakiety, rad.</param>
/// <param name="Stage">Człon, z którym odpada; 0 = nigdy.</param>
public sealed record PlacedPart(
    int Number, string Id, PartType Type, Vector3 Place, float Angle,
    int Stage)
{
    /// <summary>Czy to fragment kadłuba, a nie coś przyczepionego z boku.
    /// </summary>
    public bool OnAxis =>
        Type.Radius > 0 && Place.X * Place.X + Place.Z * Place.Z < 0.01f;

    /// <summary>Wysokość górnego końca nad podstawą rakiety, m.</summary>
    public double Top => Place.Y + Type.Length;

    /// <summary>Nazwa modelu, który teraz widać.</summary>
    /// <param name="open">Czy część jest włączona.</param>
    public string ModelNow(bool open) =>
        ((open ? Type.OpenModel : null) ?? Type.Model).ToLowerInvariant();

    /// <summary>Obrót z układu części do układu rakiety.</summary>
    public Quaternion Rotation =>
        new(0, (float)Portable.Sin(Angle / 2), 0,
            (float)Portable.Cos(Angle / 2));
}
