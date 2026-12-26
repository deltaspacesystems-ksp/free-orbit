using System.Text.Json.Serialization;

namespace Kosmos;

/// <summary>Rakieta z pliku w <c>rockets/</c>.</summary>
public sealed record Rocket
{
    // Rakieta z samym wyglądem ma dyszę wychylaną o 5 stopni.
    const double PlainGimbal = 0.087;

    const double StandardGravity = 9.80665;     // m/s², z definicji Isp

    /// <summary>Nazwa na ekranie.</summary>
    public required string Name { get; init; }

    /// <summary>Jedno zdanie do menu.</summary>
    public string About { get => field ?? ""; init; } = "";

    /// <summary>
    /// Części od dołu do góry. Z nich biorą się wtedy masy, ciąg i człony,
    /// więc reszty pól nie trzeba podawać.
    /// </summary>
    public PartEntry[] Parts { get => field ?? []; init; } = [];

    /// <summary>Masa bez paliwa, kg.</summary>
    public double DryMass { get; init; }

    /// <summary>Masa pełnych zbiorników, kg.</summary>
    public double FuelMass { get; init; }

    /// <summary>Pełny ciąg, N.</summary>
    public double Thrust { get; init; }

    /// <summary>Impuls właściwy, s.</summary>
    public double Isp { get; init; }

    /// <summary>Współczynnik oporu razy pole przekroju, m².</summary>
    public double DragArea { get; init; }

    /// <summary>Pole skrzydeł, m²; 0 = bez siły nośnej.</summary>
    public double WingArea { get; init; }

    /// <summary>Temperatura, w której poszycie puszcza, K.</summary>
    // Generator JSON nie zna wartości początkowych, stąd ta w odczycie.
    public double HeatLimit { get => field == 0 ? 1500 : field; init; }

    /// <summary>
    /// Siła powietrza z boku, która łamie kadłub, N. Bez niej liczy się
    /// 0,6 ciągu, ale co najmniej 6 g pustej rakiety.
    /// </summary>
    public double SideLimit
    {
        get => field == 0
            ? Math.Max(0.6 * Thrust, 6 * StandardGravity * DryMass)
            : field;
        init;
    }

    /// <summary>
    /// Środek masy bez paliwa, w długościach rakiety od podstawy; bez niego
    /// 0,42, bo ciężkie silniki siedzą na dole.
    /// </summary>
    public double DryCenter { get => field == 0 ? 0.42 : field; init; }

    /// <summary>Wygląd i wymiary.</summary>
    public RocketLook Look { get; init; } = null!;

    /// <summary>Części na swoich miejscach; puste = rakieta bez części.
    /// </summary>
    [JsonIgnore]
    public PlacedPart[] Placed { get; init; } = [];

    /// <summary>Silniki, które pracują w tym członie, od najmocniejszego.
    /// </summary>
    [JsonIgnore]
    public PlacedPart[] Engines { get; init; } = [];

    /// <summary>Części, które dają prąd, biorą go albo trzymają.</summary>
    [JsonIgnore]
    internal PlacedPart[] PoweredParts { get; init; } = [];

    /// <summary>Czy są wśród nich panele.</summary>
    [JsonIgnore]
    internal bool HasPanels { get; init; }

    /// <summary>Wszystkie akumulatory razem.</summary>
    [JsonIgnore]
    internal Battery Battery { get; init; }

    /// <summary>Dane z pliku, z których policzono resztę.</summary>
    [JsonIgnore]
    internal Rocket? Source { get; init; }

    /// <summary>To, co zostaje po odrzuceniu członu; brak = ostatni.
    /// </summary>
    [JsonIgnore]
    public Rocket? Next { get; init; }

    /// <summary>To, co wtedy odpada i leci dalej samo.</summary>
    [JsonIgnore]
    public Rocket? Spent { get; init; }

    /// <summary>
    /// Jaka część ciągu idzie w bok przy największym wychyleniu dysz.
    /// </summary>
    [JsonIgnore]
    internal double GimbalShare { get; init; } = PlainGimbal;

    /// <summary>Wysokość wychylanych dysz nad podstawą, m.</summary>
    [JsonIgnore]
    internal double GimbalHeight { get; init; }

    /// <summary>O ile wyżej niż cała rakieta zaczyna się ten człon, m.
    /// </summary>
    [JsonIgnore]
    public double Floor { get; init; }

    /// <summary>Dno zbiorników pracującego członu, m od podstawy.</summary>
    [JsonIgnore]
    public double FuelBottom
    {
        get => field > 0
            ? field : RocketLook.NozzleLength * Look.Radius;
        init;
    }

    /// <summary>Wysokość tych zbiorników, m.</summary>
    [JsonIgnore]
    public double FuelLength
    {
        get => field > 0 ? field : Look.TankLength;
        init;
    }

    /// <summary>Prędkość wylotowa gazów, m/s.</summary>
    [JsonIgnore]
    public double ExhaustVelocity => Isp * StandardGravity;
}

/// <summary>Wymiary i kolory rakiety. Wszystkie długości w metrach.</summary>
public sealed record RocketLook
{
    // Długość dyszy w promieniach kadłuba, jak NOZZLE w rocket.glsl.
    internal const float NozzleLength = 1.3f;

    /// <summary>Promień kadłuba.</summary>
    public required float Radius { get; init; }

    /// <summary>Długość zbiornika.</summary>
    public required float TankLength { get; init; }

    /// <summary>Długość nosa.</summary>
    public required float NoseLength { get; init; }

    /// <summary>Wysięg stateczników; 0 = bez nich.</summary>
    public required float FinSpan { get; init; }

    /// <summary>Rozpiętość od końca do końca; 0 = bez skrzydeł.</summary>
    public float WingSpan { get; init; }

    /// <summary>Szerokość skrzydła przy kadłubie.</summary>
    public float WingChord { get; init; }

    /// <summary>Kolor kadłuba.</summary>
    public required Color Body { get; init; }

    /// <summary>Kolor nosa i stateczników.</summary>
    public required Color Accent { get; init; }

    /// <summary>Długość całej rakiety.</summary>
    [JsonIgnore]
    public float Length => NozzleLength * Radius + TankLength + NoseLength;
}
