using System.Text.Json.Serialization;
using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Gwiazda, planeta albo księżyc z pliku w <c>bodies/</c>.</summary>
public sealed record Body
{
    /// <summary>Nazwa na ekranie.</summary>
    public required string Name { get; init; }

    /// <summary>Promień, m.</summary>
    public required double Radius { get; init; }

    /// <summary>Przyspieszenie grawitacyjne przy gruncie, m/s².</summary>
    public required double SurfaceGravity { get; init; }

    /// <summary>
    /// Współczynnik J2 spłaszczonej grawitacji, liczony dla
    /// <see cref="Radius"/>; 0 = ciągnie jak kula. Ziemia ma 0,00109.
    /// </summary>
    public double Oblateness { get; init; }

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

    /// <summary>Rzeźba i fotometria skał Księżyca.</summary>
    internal bool Lunar => Maps == "ksiezyc" && Atmosphere is null
        && Ground == GroundKind.Rock;

    /// <summary>
    /// Prawdziwy średni kolor ciała, do którego gra przebarwia mapę; brak =
    /// kolory takie jak w mapie. Kolory z pomiarów liczy narzedzia/barwy.py.
    /// </summary>
    public Color? Color { get; init; }

    /// <summary>Z czego jest powierzchnia z mapy.</summary>
    public GroundKind Ground { get; init; }

    /// <summary>Rzeźba drobniejsza niż mapa; brak = gładko.</summary>
    public Relief? Relief { get; init; }

    /// <summary>Pierścienie w płaszczyźnie równika.</summary>
    public Rings? Rings { get; init; }

    /// <summary>Pokrywa chmur zamiast <see cref="Clouds"/>.</summary>
    public CloudDeck? Deck { get; init; }

    /// <summary>Tylko gdy <see cref="Ground"/> to gaz.</summary>
    public GasLayers? Gas { get; init; }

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
    public double HighestGround =>
        (Surface?.Height?.Highest ?? 0) + (Relief?.Most ?? 0);

    /// <summary>
    /// Stan powietrza na wysokości w metrach; same zera w próżni.
    /// </summary>
    public Air AirAt(double altitude) =>
        Atmosphere is { } air && altitude < air.Height
            ? air.At(altitude, Radius, SurfaceGravity)
            : default;

    /// <summary>
    /// Kierunek od środka ciała, w jego układzie, do miejsca o podanej
    /// szerokości i długości w stopniach.
    /// </summary>
    internal static Vector3D Toward(double latitude, double longitude)
    {
        (double sinUp, double cosUp) =
            Portable.SinCos(double.DegreesToRadians(latitude));
        (double sinEast, double cosEast) =
            Portable.SinCos(double.DegreesToRadians(longitude));
        return new(cosUp * sinEast, cosUp * cosEast, -sinUp);
    }

    /// <summary>Kierunek od środka do bieguna północnego.</summary>
    [JsonIgnore]
    public Vector3D NorthPole => Spin?.Pole ?? -BodyAxes.Fixed.South;

    /// <summary>Kierunki osi ciała w podanym czasie świata.</summary>
    public BodyAxes AxesAt(double time) =>
        Spin?.AxesAt(time) ?? BodyAxes.Fixed;

    /// <summary>
    /// Wysokość gruntu w metrach w kierunku podanym w układzie ciała.
    /// </summary>
    public double GroundAt(Vector3D direction)
    {
        double height = TerrainAt(direction);
        foreach (LaunchSite site in LaunchSites)
            if (site.Deck > 0 && site.HasDeckAt(direction.Unit, Radius))
                return height + site.Deck;
        return height;
    }

    /// <summary>To samo bez stołów startowych, m.</summary>
    internal double TerrainAt(Vector3D direction)
    {
        if (Gas is { } gas) return gas.Floor;
        double ground = Surface?.Height?.HeightAt(direction) ?? 0;
        if (Relief is not { } relief) return ground;
        Vector3D q = direction.Unit;
        double height = ground + ReliefMap.HeightAt(
            relief, q, Radius, ground, Ground == GroundKind.Living, Lunar);
        foreach (LaunchSite site in LaunchSites)
        {
            if (site.Orbit > 0 || site.Runway != null) continue;
            double wild = site.WildnessAt(q, Radius, Lunar);
            if (wild == 1) continue;
            double level = LevelOf(site);
            height = level + (height - level) * wild;
        }
        return height;
    }

    /// <summary>Wysokość wyrównanego terenu platformy, m.</summary>
    internal double LevelOf(LaunchSite site) =>
        Surface?.Height?.HeightAt(site.Direction) ?? 0;

    /// <summary>Gęstość powietrza (kg/m³) na wysokości w metrach.</summary>
    public double AirDensity(double altitude) => AirAt(altitude).Density;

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

/// <summary>
/// Z czego jest powierzchnia. Numery jak w common.glsl.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<GroundKind>))]
public enum GroundKind
{
    /// <summary>Skały, kratery i pył.</summary>
    Rock,

    /// <summary>
    /// Niebieskie miejsca na mapie to morza, a zielone porastają rośliny.
    /// </summary>
    Living,

    /// <summary>Same chmury; patrz <see cref="GasLayers"/>.</summary>
    Gas,
}

/// <summary>
/// Pokrywa chmur bez przerw nad całym ciałem, jak na Wenus.
/// </summary>
public sealed record CloudDeck
{
    /// <summary>Wysokość podstawy, m.</summary>
    public required float Bottom { get; init; }

    /// <summary>Wysokość wierzchu, m.</summary>
    public required float Top { get; init; }

    /// <summary>Grubość optyczna.</summary>
    public required float Depth { get; init; }

    /// <summary>Barwa oglądana z kosmosu.</summary>
    public required Color Color { get; init; }
}

/// <summary>
/// Chmury planety gazowej. Wysokości w metrach od poziomu, na którym
/// ciśnienie wynosi 1 bar, czyli od <see cref="Body.Radius"/>.
/// </summary>
public sealed record GasLayers
{
    /// <summary>Szczyty najwyższych chmur.</summary>
    public required float CloudTop { get; init; }

    /// <summary>Od tej wysokości w dół jest już tylko mrok.</summary>
    public required float CloudBottom { get; init; }

    /// <summary>Grubość optyczna całej warstwy chmur.</summary>
    public required float Depth { get; init; }

    /// <summary>Tu ciśnienie zgniata każdy statek.</summary>
    public required float Floor { get; init; }

    /// <summary>Wiatry, wiry i pioruny; brak = spokojne chmury.</summary>
    public GasStorms? Storms { get; init; }
}

/// <summary>
/// Pierścienie z lodowych okruchów. Układ jasnych i ciemnych pasów jest taki
/// jak u Saturna, rozciągnięty między podane krawędzie.
/// </summary>
public sealed record Rings
{
    /// <summary>Wewnętrzna krawędź od środka ciała, m.</summary>
    public required double Inner { get; init; }

    /// <summary>Zewnętrzna krawędź od środka ciała, m.</summary>
    public required double Outer { get; init; }

    /// <summary>
    /// Grubość, m. Prawdziwe mają kilkadziesiąt metrów, ale w takich nie
    /// byłoby gdzie wlecieć.
    /// </summary>
    public required double Thickness { get; init; }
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

    /// <summary>
    /// Start z kołowej orbity na tej wysokości, m; 0 = z platformy.
    /// </summary>
    public double Orbit { get; init; }

    /// <summary>
    /// Promień wyrównanego terenu wokół platformy, m; 0 = 150. Dalej, do
    /// 2,5 raza tyle (do 4 na Księżycu), grunt przechodzi w dziki.
    /// </summary>
    public double Clear { get => field == 0 ? 150 : field; init; }

    /// <summary>
    /// Kurs pasa startowego, stopnie od północy na wschód; brak = to
    /// platforma. Miejsce jest wtedy progiem pasa i musi leżeć na terenie
    /// wyrównanym dla innej platformy.
    /// </summary>
    public double? Runway { get; init; }

    /// <summary>
    /// Nazwa pliku z <c>sites/</c> z budynkami; brak = goły grunt.
    /// </summary>
    public string? Complex { get; init; }

    /// <summary>Wysokość stołu startowego nad gruntem, m.</summary>
    public double Deck { get; init; }

    /// <summary>Promień stołu, m; 0 = 4.</summary>
    public double DeckRadius
    {
        get => field == 0 ? 4 : field;
        init;
    }

    /// <summary>Czy w tym kierunku od środka ciała jest stół.</summary>
    internal bool HasDeckAt(Vector3D q, double radius) =>
        (q - Direction).Length * radius <= DeckRadius;

    /// <summary>
    /// Ile w tym miejscu jest dzikiego terenu: 0 = wyrównany.
    /// </summary>
    /// <param name="q">Kierunek od środka ciała, długości 1.</param>
    /// <param name="radius">Promień ciała, m.</param>
    /// <param name="lunar">Czy zachować nierówny skraj placu.</param>
    internal double WildnessAt(Vector3D q, double radius, bool lunar)
    {
        Vector3D offset = q - Direction;
        double away = offset.Length * radius;
        if (lunar && away > Clear && away < 4 * Clear)
        {
            Vector3D d = offset * (radius / away);
            double edge = d.X * d.Y + d.Z * (d.Y - d.X);
            away = Clear + (away - Clear) * (1 + 0.45 * edge);
        }
        double part = Math.Clamp((away - Clear) / (1.5 * Clear), 0, 1);
        return part * part * (3 - 2 * part);
    }

    /// <summary>Kierunek od środka ciała, w jego układzie.</summary>
    [JsonIgnore]
    public Vector3D Direction => Body.Toward(Latitude, Longitude);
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

    /// <summary>
    /// Czy kąty liczą się od równika ciała, wokół którego krąży, a nie od
    /// płaszczyzny układu. Tak podaje się orbity księżyców.
    /// </summary>
    public bool Equatorial { get; init; }

    /// <summary>
    /// Gdzie orbita przecina swoją płaszczyznę odniesienia, idąc na północ,
    /// stopnie. Zero to ten sam kierunek co w <see cref="Kosmos.Spin"/>.
    /// </summary>
    public double Node { get; init; }

    /// <summary>
    /// Kąt od tego przecięcia do perycentrum wzdłuż orbity, stopnie.
    /// </summary>
    public double Periapsis { get; init; }

    /// <summary>Kąt od perycentrum na starcie, stopnie.</summary>
    public double Phase { get; init; }

    /// <summary>
    /// Położenie (m) i prędkość (m/s) względem ciała, wokół którego krąży.
    /// </summary>
    /// <param name="mu">G razy suma obu mas, m³/s².</param>
    /// <param name="parent">Ciało, wokół którego krąży.</param>
    public (Vector3D Position, Vector3D Velocity) Start(
        double mu, Body parent)
    {
        double angle = double.DegreesToRadians(Phase);
        double parameter = Distance * (1 - Eccentricity * Eccentricity);
        double distance =
            parameter / (1 + Eccentricity * Portable.Cos(angle));

        var (toPeriapsis, ahead) =
            Plane(Equatorial ? parent.NorthPole : -BodyAxes.Fixed.South);
        Vector3D direction =
            toPeriapsis * Portable.Cos(angle) + ahead * Portable.Sin(angle);
        Vector3D heading = ahead * (Eccentricity + Portable.Cos(angle))
            - toPeriapsis * Portable.Sin(angle);
        return (direction * distance, heading * Math.Sqrt(mu / parameter));
    }

    /// <summary>Kierunek do perycentrum i kierunek lotu w nim.</summary>
    /// <param name="north">Oś płaszczyzny, od której liczą się kąty.</param>
    internal (Vector3D ToPeriapsis, Vector3D Ahead) Plane(Vector3D north)
    {
        Vector3D zero = BodyAxes.Fixed.Meridian;
        zero = (zero - north * Dot(zero, north)).Unit;
        var (nodeSin, nodeCos) =
            Portable.SinCos(double.DegreesToRadians(Node));
        var (tiltSin, tiltCos) =
            Portable.SinCos(double.DegreesToRadians(Inclination));
        var (turnSin, turnCos) =
            Portable.SinCos(double.DegreesToRadians(Periapsis));

        Vector3D aside = Cross(north, zero);
        Vector3D node = zero * nodeCos + aside * nodeSin;
        Vector3D climb = (aside * nodeCos - zero * nodeSin) * tiltCos
            + north * tiltSin;
        return (
            node * turnCos + climb * turnSin,
            climb * turnCos - node * turnSin);
    }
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

    /// <summary>
    /// Południowy skraj pasa, w którym są, stopnie. Równe skraje = wszędzie.
    /// </summary>
    public float CirrusSouth { get; init; }

    /// <summary>Północny skraj tego pasa, stopnie.</summary>
    public float CirrusNorth { get; init; }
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
