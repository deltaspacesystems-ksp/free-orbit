using System.Text.Json.Serialization;
using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Gwiazda, planeta albo księżyc z pliku w <c>bodies/</c>.</summary>
public sealed record Body
{
    const double HeatRatio = 1.4;       // cp/cv powietrza

    /// <summary>Nazwa na ekranie.</summary>
    public required string Name { get; init; }

    /// <summary>Promień, m.</summary>
    public required double Radius { get; init; }

    /// <summary>Przyspieszenie grawitacyjne przy gruncie, m/s².</summary>
    public required double SurfaceGravity { get; init; }

    /// <summary>Skąd można startować; brak = znikąd.</summary>
    // Generator JSON nie zna wartości początkowych, stąd ta w odczycie.
    public LaunchSite[] LaunchSites { get => field ?? []; init; } = [];

    /// <summary>Orbita startowa; brak = środek układu.</summary>
    public BodyOrbit? Orbit { get; init; }

    /// <summary>Obrót wokół osi; brak = ciało się nie obraca.</summary>
    public Spin? Spin { get; init; }

    /// <summary>Atmosfera; brak = próżnia aż do gruntu.</summary>
    public Atmosphere? Atmosphere { get; init; }

    /// <summary>Warstwa chmur; wymaga atmosfery.</summary>
    public Clouds? Clouds { get; init; }

    /// <summary>
    /// Kolor światła gwiazdy. Ciało ma dokładnie jedno z trzech pól: to,
    /// <see cref="Look"/> albo <see cref="Maps"/>.
    /// </summary>
    public Color? Light { get; init; }

    /// <summary>Wygląd wymyślonej powierzchni.</summary>
    public BodyLook? Look { get; init; }

    /// <summary>
    /// Nazwa map prawdziwej powierzchni w folderze <c>maps/</c>, na przykład
    /// "ziemia" dla ziemia.color, ziemia.height i ziemia.lights.
    /// </summary>
    public string? Maps { get; init; }

    /// <summary>Wczytane mapy; brak = powierzchnia wymyślona.</summary>
    [JsonIgnore]
    public Surface? Surface { get; init; }

    /// <summary>G razy masa, m³/s².</summary>
    [JsonIgnore]
    public double Mu => SurfaceGravity * Radius * Radius;

    /// <summary>Wysokość, na której kończy się powietrze, m.</summary>
    [JsonIgnore]
    public double AtmosphereTop => Atmosphere?.Height ?? 0;

    /// <summary>Najwyższe miejsce na powierzchni, m.</summary>
    [JsonIgnore]
    public double HighestGround => Surface?.Height?.Highest ?? 0;

    /// <summary>
    /// Prędkość dźwięku, m/s. Wynika z tego, jak szybko rzednie powietrze,
    /// bo jedno i drugie zależy od jego temperatury.
    /// </summary>
    [JsonIgnore]
    public double SoundSpeed => Math.Sqrt(
        HeatRatio * SurfaceGravity * (Atmosphere?.ScaleHeight ?? 0));

    /// <summary>Kierunek od środka do bieguna północnego.</summary>
    [JsonIgnore]
    public Vector3D NorthPole => Spin?.Pole ?? -BodyAxes.Fixed.South;

    /// <summary>Kierunki osi ciała w podanym czasie świata.</summary>
    public BodyAxes AxesAt(double time) =>
        Spin?.AxesAt(time) ?? BodyAxes.Fixed;

    /// <summary>
    /// Wysokość gruntu w metrach w kierunku podanym w układzie ciała.
    /// </summary>
    public double GroundAt(Vector3D direction) =>
        Surface?.Height?.HeightAt(direction) ?? 0;

    /// <summary>Gęstość powietrza (kg/m³) na wysokości w metrach.</summary>
    public double AirDensity(double altitude) =>
        Atmosphere is { } air && altitude < air.Height
            ? air.Density * Math.Exp(-Math.Max(altitude, 0) / air.ScaleHeight)
            : 0;

    /// <summary>
    /// Prędkość gruntu (m/s) wynikająca z obrotu, w punkcie podanym względem
    /// środka ciała.
    /// </summary>
    public Vector3D GroundVelocityAt(Vector3D position) => Spin is { } spin
        ? Cross(NorthPole, position) * (Math.Tau / spin.Day)
        : default;

    /// <summary>
    /// Prędkość powietrza (m/s) względem gruntu, w punkcie podanym względem
    /// środka ciała. Powietrze krąży na wschód wokół osi, razem z chmurami.
    /// </summary>
    // shortcut: wiatr jednakowy na każdej wysokości i bez porywów; tu wejdą
    // prądy w chmurach.
    public Vector3D WindAt(Vector3D position) =>
        Cross(NorthPole, position) * ((Atmosphere?.Wind ?? 0) / Radius);

    /// <summary>
    /// Kierunek na wschód w punkcie podanym względem środka ciała; zero nad
    /// biegunem.
    /// </summary>
    public Vector3D EastAt(Vector3D position) =>
        Cross(NorthPole, position).Unit;
}

/// <summary>Miejsce na powierzchni, z którego startują rakiety.</summary>
public sealed record LaunchSite
{
    /// <summary>Nazwa na ekranie.</summary>
    public required string Name { get; init; }

    /// <summary>Szerokość geograficzna, stopnie; na południu ujemna.</summary>
    public required double Latitude { get; init; }

    /// <summary>Długość geograficzna, stopnie; na zachodzie ujemna.</summary>
    public required double Longitude { get; init; }

    /// <summary>Kierunek od środka ciała, w jego układzie.</summary>
    [JsonIgnore]
    public Vector3D Direction
    {
        get
        {
            double latitude = double.DegreesToRadians(Latitude);
            double longitude = double.DegreesToRadians(Longitude);
            return new(
                Math.Cos(latitude) * Math.Sin(longitude),
                Math.Cos(latitude) * Math.Cos(longitude),
                -Math.Sin(latitude));
        }
    }
}

/// <summary>
/// Orbita startowa. Potem ciało porusza się już tylko pod wpływem grawitacji.
/// </summary>
public sealed record BodyOrbit
{
    /// <summary>Nazwa pliku ciała, wokół którego krąży.</summary>
    public required string Around { get; init; }

    /// <summary>Półoś wielka, m.</summary>
    public required double Distance { get; init; }

    /// <summary>Mimośród: 0 to okrąg.</summary>
    public double Eccentricity { get; init; }

    /// <summary>Nachylenie, stopnie.</summary>
    public double Inclination { get; init; }

    /// <summary>Kąt od perycentrum na starcie, stopnie.</summary>
    public double Phase { get; init; }

    /// <summary>
    /// Położenie (m) i prędkość (m/s) względem ciała, wokół którego krąży.
    /// </summary>
    /// <param name="mu">G razy suma obu mas, m³/s².</param>
    public (Vector3D Position, Vector3D Velocity) Start(double mu)
    {
        double angle = double.DegreesToRadians(Phase);
        double tilt = double.DegreesToRadians(Inclination);
        double parameter = Distance * (1 - Eccentricity * Eccentricity);
        double distance =
            parameter / (1 + Eccentricity * Math.Cos(angle));

        Vector3D toPeriapsis = new(0, 1, 0);
        Vector3D ahead = new(Math.Cos(tilt), 0, -Math.Sin(tilt));
        Vector3D direction =
            toPeriapsis * Math.Cos(angle) + ahead * Math.Sin(angle);
        Vector3D heading = ahead * (Eccentricity + Math.Cos(angle))
            - toPeriapsis * Math.Sin(angle);
        return (direction * distance, heading * Math.Sqrt(mu / parameter));
    }
}

/// <summary>Powietrze: opór, siła nośna i kolor nieba.</summary>
public sealed record Atmosphere
{
    /// <summary>Powyżej tej wysokości w metrach nie ma oporu.</summary>
    public required double Height { get; init; }

    /// <summary>Co tyle metrów gęstość spada e razy.</summary>
    public required double ScaleHeight { get; init; }

    /// <summary>Gęstość przy gruncie, kg/m³.</summary>
    public required double Density { get; init; }

    /// <summary>
    /// Rozpraszanie czerwieni, zieleni i błękitu, milionowe części 1/m.
    /// </summary>
    public required float[] Scatter { get; init; }

    /// <summary>Zamglenie, milionowe części 1/m.</summary>
    public required float Haze { get; init; }

    /// <summary>
    /// Ozon: 1 to tyle co na Ziemi, 0 to brak. Barwi zmierzch na granatowo.
    /// </summary>
    public float Ozone { get; init; }

    /// <summary>Wiatr na równiku, m/s; dodatni wieje na wschód.</summary>
    public double Wind { get; init; }
}

/// <summary>Warstwa chmur.</summary>
public sealed record Clouds
{
    /// <summary>Wysokość podstawy, m.</summary>
    public required float Bottom { get; init; }

    /// <summary>Wysokość szczytów, m.</summary>
    public required float Top { get; init; }

    /// <summary>Średni ułamek zakrytego nieba, 0 do 1.</summary>
    public required float Coverage { get; init; }

    /// <summary>
    /// Jak mocno chmury układają się w pasy, 0 do 1: więcej na równiku
    /// i około 60 stopni, mniej nad pustyniami około 30.
    /// </summary>
    public float Bands { get; init; }

    /// <summary>
    /// Tłumienie światła, 1/m: co tyle metrów, ile wynosi odwrotność, światło
    /// słabnie e razy.
    /// </summary>
    public required float Extinction { get; init; }

    /// <summary>
    /// Ile nieba zajmują cienkie chmury lodowe wysoko nad resztą, 0 do 1.
    /// </summary>
    public float Cirrus { get; init; }
}

/// <summary>Kolory i kształt kontynentów.</summary>
public sealed record BodyLook
{
    /// <summary>Niziny.</summary>
    public required Color Lowland { get; init; }

    /// <summary>Wyżyny.</summary>
    public required Color Highland { get; init; }

    /// <summary>Woda przy brzegu.</summary>
    public required Color ShallowWater { get; init; }

    /// <summary>Otwarty ocean.</summary>
    public required Color DeepWater { get; init; }

    /// <summary>Lód na biegunach.</summary>
    public required Color Ice { get; init; }

    /// <summary>
    /// Przewaga lądu: -0.3 to prawie sam ocean, 0.5 to brak wody.
    /// </summary>
    public required float LandBias { get; init; }

    /// <summary>
    /// Sinus szerokości, od której leży lód; 2 = brak lodu.
    /// </summary>
    public required float IceFrom { get; init; }

    /// <summary>Inna liczba (0 do 100) daje inne kontynenty.</summary>
    public required float Seed { get; init; }
}
