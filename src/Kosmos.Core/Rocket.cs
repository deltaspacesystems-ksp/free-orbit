using System.Text.Json.Serialization;

namespace Kosmos;

/// <summary>Rakieta z pliku w <c>rockets/</c>.</summary>
public sealed record Rocket
{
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

    /// <summary>Dysze tych silników, każda osobno.</summary>
    [JsonIgnore]
    internal Nozzle[] Nozzles { get; init; } = [];

    /// <summary>Płaty; puste = liczy się wygląd.</summary>
    [JsonIgnore]
    internal AirSurface[] Surfaces { get; init; } = [];

    /// <summary>Bloki dysz sterujących.</summary>
    [JsonIgnore]
    internal JetBlock[] Jets { get; init; } = [];

    /// <summary>Hydrazyna do nich, kg, wliczona w <see cref="DryMass"/>.
    /// </summary>
    [JsonIgnore]
    internal double Monopropellant { get; init; }

    /// <summary>Moment wszystkich kół reakcyjnych, N·m, i ile obrotu
    /// przyjmą, N·m·s.</summary>
    [JsonIgnore]
    internal (double Torque, double Momentum) Wheels { get; init; }

    /// <summary>
    /// Ile paliwa, ciekłego i stałego, zostaje w tych pracujących
    /// zbiornikach, które lecą z następnym członem, kg.
    /// </summary>
    [JsonIgnore]
    internal (double Liquid, double Solid) Kept { get; init; }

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

    /// <summary>
    /// Wszystkie pracujące silniki na paliwo stałe razem. Raz zapalone
    /// palą się pełnym ciągiem, aż zgasną puste.
    /// </summary>
    [JsonIgnore]
    internal Motor Solid { get; init; }

    /// <summary>
    /// Silniki odrzutowe razem, z ciągiem na postoju przy gruncie; paliwo
    /// mają wspólne z rakietowymi.
    /// </summary>
    [JsonIgnore]
    internal Motor Air { get; init; }

    /// <summary>Reszta silników i paliwa: to, czym steruje ciąg.</summary>
    [JsonIgnore]
    internal Motor Liquid
    {
        get
        {
            if (Solid.Fuel == 0 && Air.Thrust == 0)
                return new(FuelMass, Thrust, ExhaustVelocity);
            double thrust = Thrust - Solid.Thrust - Air.Thrust;
            return new(
                FuelMass - Solid.Fuel, Math.Max(thrust, 0),
                thrust > 0
                    ? thrust / (Thrust / ExhaustVelocity
                        - Solid.Flow - Air.Flow)
                    : 1);
        }
    }

    /// <summary>
    /// O ile rakieta zmieni prędkość na takim paliwie i pełnym ciągu, m/s
    /// (wzór Ciołkowskiego). Póki palą się oba rodzaje, liczy się ich
    /// wspólna prędkość wylotowa.
    /// </summary>
    /// <param name="liquid">Paliwo sterowanych silników, kg.</param>
    /// <param name="solid">Paliwo stałe, kg.</param>
    internal double SpeedFrom(double liquid, double solid)
    {
        Motor one = Liquid, two = Solid;
        // Odrzutowiec bez rakiety liczy się tak, jakby leciał przy ziemi.
        if (one.Thrust == 0) one = Air with { Fuel = one.Fuel };
        if (one.Thrust == 0) liquid = 0;
        double mass = DryMass + liquid + solid;
        double Gain(double exhaust, double burned)
        {
            double before = mass;
            mass -= burned;
            return exhaust * Portable.Log(before / mass);
        }
        double both = liquid > 0 && solid > 0 && one.Thrust > 0
            ? Math.Min(liquid / one.Flow, solid / two.Flow) : 0;
        double speed = both == 0 ? 0 : Gain(
            (one.Thrust + two.Thrust) / (one.Flow + two.Flow),
            both * (one.Flow + two.Flow));
        speed += Gain(two.Exhaust, Math.Max(solid - both * two.Flow, 0));
        return speed
            + Gain(one.Exhaust, Math.Max(liquid - both * one.Flow, 0));
    }

    /// <summary>To, co zostaje po odrzuceniu członu; brak = ostatni.
    /// </summary>
    [JsonIgnore]
    public Rocket? Next { get; init; }

    /// <summary>To, co wtedy odpada: jeden człon albo kilka bocznych
    /// rakiet, a każda leci dalej sama.</summary>
    [JsonIgnore]
    public Rocket[] Spent { get; init; } = [];

    /// <summary>
    /// Miejsce osi tego, co odpadło, względem osi całej rakiety, m; Y to
    /// zawsze zero.
    /// </summary>
    [JsonIgnore]
    internal Vector3D Aside { get; init; }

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

/// <summary>Silniki jednego rodzaju liczone razem.</summary>
/// <param name="Fuel">Pełny zapas ich paliwa, kg.</param>
/// <param name="Thrust">Pełny ciąg, N.</param>
/// <param name="Exhaust">Prędkość wylotowa gazów, m/s.</param>
readonly record struct Motor(
    double Fuel, double Thrust, double Exhaust)
{
    /// <summary>Zużycie przy pełnym ciągu, kg/s.</summary>
    public double Flow => Thrust > 0 ? Thrust / Exhaust : 0;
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
