// Mapy pogody całej planety: r wysokość kłębów, g udział warstw, b wysokie
// chmury, a pokrycie. Robi je narzedzia/chmury.py.
layout(set = 0, binding = 17) uniform samplerCube cloudMaps[MAX_MAPPED];

// Długości fal szumu, m. Mapa zachmurzenia składa się z dwóch
// o niewspółmiernych długościach i różnych obrotach; sam jeden powtarzałby
// się co kilka kilometrów i było to widać.
const float HEAP_WAVE = 10900.0;        // chmury co 1800 m
const float BROAD_WAVE = 39700.0;       // i ich skupiska co 5 km
const float CELLS = 1.5;                // jak mocno dzielą się na kłęby

// Grubość chmur, m: mały i wyrośnięty cumulus, warstwa i warstwa deszczowa.
// Burzowa sięga tropopauzy, czyli cloudTop.
const float SMALL_CUMULUS = 850.0;
const float LARGE_CUMULUS = 3800.0;
const float SHEET = 500.0;
const float RAIN_SHEET = 2600.0;

// O ile długości fali na godzinę szum przesuwa się, zmieniając pogodę
// i kształt chmur. Wielokrotności 0.001, jak WeatherPeriod w SceneData.cs.
const float WEATHER_PACE = 0.25;
const float SHAPE_PACE = 1.5;

// Prognoza wokół platformy, jak Forecast.cs.
const int CLEAR = 1;
const int CUMULUS = 2;
const int FLOCKS = 3;
const int TOWERS = 4;
const int SHEETS = 5;
const int RAINY = 6;
const int STORMY = 7;
const float FORECAST_HOLDS = 60000.0;       // m od platformy
const float FORECAST_ENDS = 140000.0;

// Od tego promienia pogoda układa się w wielkie niże, m.
const float LARGE_BODY = 3e6;

const float PUFF_MEAN = 0.55;           // średnia wartość szumu komórkowego

// Skośne cięcie szumu: warstwa chmur nie leży wtedy wzdłuż jego krawędzi,
// więc z orbity nie widać, że wzór się powtarza.
const mat3 TILTED = mat3(
    0.80, 0.36, -0.48,
    -0.60, 0.48, -0.64,
    0.00, 0.80, 0.60);

const mat3 TURNED = mat3(
    0.48, -0.60, 0.64,
    0.80, 0.60, 0.00,
    -0.36, 0.53, 0.77);

// Pogoda w danym miejscu; wszystko 0..1.
struct Weather {
    float coverage;     // ułamek zakrytego nieba
    float tall;         // 0 małe kłęby, 1 wyrośnięte
    float layered;      // 0 kłęby, 1 płaska warstwa po horyzont
    float storm;        // chmura burzowa z kowadłem
    float rain;
    float middle;       // średnie piętro: altocumulusy
    vec4 cell;          // kierunek osi burzy ze środka ciała i jej siła 0..1
};

const vec4 NO_STORM = vec4(0.0);

// Kształt i strzępy z jednego odczytu.
vec2 cloudNoise(vec3 p) { return textureLod(noiseVolume, p, 0.0).rg; }

// Miejsce w polu chmur, które wiatr przyniósł do p: układ ciała obrócony
// wstecz wokół osi.
vec3 upwind(Body body, vec3 p) {
    p = toBody(body, p);
    float c = cos(body.windAngle);
    float s = sin(body.windAngle);
    return vec3(p.x * c - p.y * s, p.x * s + p.y * c, p.z);
}

// Pasy pogody: chmurny równik, pogodne zwrotniki, burzowe okolice 60 stopni.
// To wschodzące i opadające gałęzie wielkich obiegów powietrza.
float cloudBand(Body body, vec3 q) {
    float sine = q.z / body.radius;
    float twice = 1.0 - 2.0 * sine * sine;      // cos(2 φ)
    return body.cloudBands * 0.22
        * (4.0 * twice * twice * twice - 3.0 * twice);
}

// Wzór drobniejszy niż piksel tylko by migotał, więc zostaje jego średnia.
float faded(float value, float mean, float wave, float pixel) {
    return mix(mean, value, clamp(2.0 - 40.0 * pixel / wave, 0.0, 1.0));
}

// Na dużej planecie jest miejsce na niże zwinięte w spirale i długie fronty:
// szum przesunięty o inny szum, rozciągnięty wzdłuż równoleżników. Około
// -0.5..0.5.
float stormSystems(vec3 q, float pixel) {
    const float swirl = 2.4e6;      // m, rozmiar wiru
    q.z *= 1.5;
    vec3 turned = vec3(
        fractalNoise(q, swirl, 3, pixel),
        fractalNoise(q.yzx + 3.1e6, swirl, 3, pixel),
        fractalNoise(q.zxy + 7.7e6, swirl, 3, pixel));
    q = TILTED * (q + turned * 1.5 * swirl);
    return fractalNoise(q, 1.6e6, 3, pixel)
        + 0.5 * fractalNoise(q.yzx, 2.7e5, 3, pixel)
        + 0.22 * fractalNoise(q.zxy, 4.6e4, 3, pixel);
}

// Czy to ciało ma mapę pogody. Puste miejsce ma jeden punkt.
bool hasCloudMap(Body body) {
    return body.map >= 0 && textureSize(cloudMaps[body.map], 0).x > 1;
}

vec4 cloudMap(Body body, vec3 q, float pixel) {
    float texel = body.radius * PI * 0.5
        / float(textureSize(cloudMaps[body.map], 0).x);
    return textureLod(
        cloudMaps[body.map], q, max(log2(pixel / texel), 0.0));
}

// Burza stoi w jednym miejscu, a jej kształt jest narysowany ręcznie, a nie
// wylosowany: wieża z kopułą i kowadło. Szum tylko go strzępi.
const float STORM_REACH = 52000.0;      // m od osi, dalej nic z niej nie ma
const float STORM_LEAN = 5000.0;        // o tyle wiatr przechyla szczyt
const float STORM_BESIDE = 7500.0;      // m od osi do platformy
const float STORM_GRID = 130000.0;      // w kostce tej wielkości co najwyżej 1

// Miejsce względem osi burzy, m: x z wiatrem, y w poprzek. Słabsza burza
// jest mniejsza.
vec2 stormPlace(Weather weather, vec3 q) {
    vec3 axis = weather.cell.xyz;
    vec3 away = q - axis * length(q);
    vec3 east = normalize(cross(vec3(0.0, 0.0, 1.0), axis));
    return vec2(dot(away, east), dot(away, cross(axis, east)))
        / weather.cell.w;
}

// Pogoda z dołożoną burzą cell w miejscu q.
Weather stormy(Weather weather, vec4 cell, vec3 q) {
    if (cell.w <= 0.05) return weather;
    float apart = length(q - cell.xyz * length(q));
    if (apart >= STORM_REACH * cell.w) return weather;
    weather.cell = cell;
    weather.storm = cell.w * smoothstep(13000.0, 5000.0, apart);
    weather.rain = max(
        weather.rain, cell.w * smoothstep(10500.0, 6500.0, apart));
    return weather;
}

// Burza, która sama wyrosła w okolicy q, albo NO_STORM. Mieści się cała
// w swojej kostce, więc nie trzeba pytać sąsiednich.
vec4 wildStorm(Body body, vec3 q) {
    vec3 ground = q * (body.radius / length(q));
    vec3 corner = floor(ground / STORM_GRID);
    vec3 middle = (corner + 0.5) * STORM_GRID;
    vec3 axis = normalize(middle);
    vec3 inside = 0.5 * STORM_GRID - abs(axis * body.radius - middle);
    float room = min(inside.x, min(inside.y, inside.z)) / STORM_REACH;
    if (room <= 0.3) return NO_STORM;
    float chance = cloudNoise(
        corner * 0.371 + body.weatherAge * WEATHER_PACE).r;
    // Na mapie burze stoją w skupiskach wyrośniętych kłębów,
    // a nie samotnie na czystym niebie.
    float likely = cloudBand(body, middle);
    if (hasCloudMap(body)) {
        vec4 seen = cloudMap(body, middle, STORM_REACH);
        likely = 0.7 * seen.r * smoothstep(0.25, 0.60, seen.a) - 0.35;
    }
    float power = smoothstep(0.55, 0.70, chance + likely);
    return vec4(axis, min(room, 1.0) * power);
}

// Pogoda zamówiona w menu. nearby to odchylenie pokrycia w tej okolicy,
// a q i pad to miejsce i platforma w polu chmur, m.
Weather plannedWeather(
    int forecast, float nearby, float tall, vec3 q, vec3 pad
) {
    if (forecast == CLEAR) return Weather(
        0.0, 0.0, 0.0, 0.0, 0.0, 0.0, NO_STORM);
    if (forecast == CUMULUS)
        return Weather(
            clamp(0.20 + nearby, 0.0, 0.6), 0.35 * tall,
            0.0, 0.0, 0.0, 0.0, NO_STORM);
    if (forecast == FLOCKS)
        return Weather(
            clamp(0.02 + nearby, 0.0, 0.4), 0.0, 0.0, 0.0, 0.0,
            clamp(0.75 + nearby, 0.4, 1.0), NO_STORM);
    if (forecast == TOWERS)
        return Weather(
            clamp(0.32 + nearby, 0.0, 0.8), 1.0,
            0.0, 0.0, 0.0, 0.0, NO_STORM);
    if (forecast == SHEETS)
        return Weather(
            clamp(0.80 + 0.5 * nearby, 0.0, 0.95), 0.0,
            1.0, 0.0, 0.0, 0.0, NO_STORM);
    if (forecast == RAINY)
        return Weather(
            1.2, 0.0, 1.0, 0.0,
            clamp(0.55 + nearby, 0.15, 1.0), 0.0, NO_STORM);
    // Jedna burza zawsze stoi tuż obok platformy.
    vec3 east = normalize(cross(vec3(0.0, 0.0, 1.0), pad));
    return stormy(
        Weather(
            clamp(0.30 + nearby, 0.0, 0.7), 0.6,
            0.0, 0.0, 0.0, 0.0, NO_STORM),
        vec4(normalize(pad + STORM_BESIDE * east), 1.0), q);
}

Weather between(Weather a, Weather b, float part) {
    return Weather(
        mix(a.coverage, b.coverage, part),
        mix(a.tall, b.tall, part),
        mix(a.layered, b.layered, part),
        mix(a.storm, b.storm, part),
        mix(a.rain, b.rain, part),
        mix(a.middle, b.middle, part),
        // Burza w zmieniającej się pogodzie rośnie albo maleje.
        a.cell.w > 0.0
            ? vec4(a.cell.xyz, a.cell.w * (1.0 - part))
            : vec4(b.cell.xyz, b.cell.w * part));
}

// Pogoda z mapy zrobionej ze zdjęć satelitarnych. Mapa zna skupiska do
// kilku kilometrów, a nearby dorysowuje mniejsze. Puste miejsca są puste.
Weather mappedWeather(Body body, vec3 q, float nearby, float pixel) {
    vec4 seen = cloudMap(body, q, pixel);
    float coverage = clamp(seen.a + 0.35 * nearby, 0.0, 1.0)
        * smoothstep(0.01, 0.12, seen.a);
    float rain = 0.8 * seen.g * smoothstep(0.9, 1.0, coverage);
    return Weather(
        coverage, seen.r, seen.g, 0.0, rain, seen.b, NO_STORM);
}

// Pogoda bez mapy, z samego szumu. groups to największe skupiska, 0..1.
Weather randomWeather(
    Body body, vec3 q, float nearby, float groups, float tall, float pixel
) {
    float fronts = body.radius > LARGE_BODY
        ? 2.3 * stormSystems(q, pixel)
        : 0.64 * (cloudNoise(q / (0.7625 * body.radius)).r - 0.5);
    // Skupiska wielkości kraju: z orbity widać duże chmurne obszary i duże
    // dziury, a nie równo rozsypane kłębki.
    float regions = faded(
        cloudNoise(TILTED * q.zxy / 1.3e6).r, 0.5, 1.3e6, pixel) - 0.5;

    // Fronty niosą warstwy, a kłęby rosną między nimi. Gdzie jest ich
    // najwięcej, z warstw pada.
    float coverage = clamp(
        body.cloudCoverage + cloudBand(body, q) + fronts + nearby
            + 1.1 * regions,
        0.0, 1.0);
    float layered = smoothstep(0.05, 0.30, fronts + 0.3 * (0.5 - groups));
    float rain = 0.8 * layered * smoothstep(0.9, 1.0, coverage);
    // Pogodne niebo jest puste: bez tego wisiałyby na nim pojedyncze kłębki
    // bez podstawy, podobne do waty.
    coverage *= smoothstep(0.18, 0.46, coverage);
    float middle = smoothstep(0.50, 0.72, faded(
        cloudNoise(TURNED * q / 210000.0).r, 0.5, 210000.0, pixel));
    return Weather(coverage, tall, layered, 0.0, rain, middle, NO_STORM);
}

// Pogoda wokół średniego pokrycia; q już po wietrze, pixel w metrach.
Weather weatherAt(Body body, vec3 q, float pixel) {
    vec2 groups = cloudNoise(
        q.yzx / 83000.0 + body.weatherAge * WEATHER_PACE);
    groups.r = faded(groups.r, 0.5, 83000.0, pixel);
    groups.g = faded(groups.g, 0.6, 83000.0, pixel);
    float patches = faded(
        cloudNoise(TILTED * q / 31000.0).r, 0.5, 31000.0, pixel);
    // Kępy chmur co 10 km: z orbity to one są najmniejsze, jakie widać.
    float clumps = faded(
        cloudNoise(TURNED * q / 61000.0).g, PUFF_MEAN, 160000.0, pixel);
    float nearby = 0.5 * (clumps - PUFF_MEAN) + 0.56 * (groups.r - 0.5)
        + 0.4 * (patches - 0.5) + 0.64 * (groups.g - 0.6);
    float tall = smoothstep(0.55, 1.0, groups.r);
    Weather found = hasCloudMap(body)
        ? mappedWeather(body, q, nearby, pixel)
        : randomWeather(body, q, nearby, groups.r, tall, pixel);
    vec4 wild = wildStorm(body, q);
    if (body.forecast <= 0.0) return stormy(found, wild, q);

    vec3 pad = upwind(
        body, body.up * (body.radius + body.altitude) + body.pad);
    // Dzika burza nie wchodzi tam, gdzie pogodę ustala prognoza.
    if (length(wild.xyz * body.radius - pad) > FORECAST_ENDS + STORM_REACH)
        found = stormy(found, wild, q);
    float apart = length(q - pad);
    float natural = smoothstep(FORECAST_HOLDS, FORECAST_ENDS, apart);
    if (natural >= 1.0) return found;
    int first = int(body.forecast);
    Weather planned = plannedWeather(first, nearby, tall, q, pad);
    float turned = body.forecast - float(first);
    if (turned > 0.0)
        planned = between(
            planned,
            plannedWeather(first + 1, nearby, tall, q, pad), turned);
    return between(planned, found, natural);
}

// Zarys burzowej wieży, narysowany ręcznie: promień w m na wysokościach
// rozłożonych równo od podstawy do szczytu. U góry kopuła, która przebija
// kowadło.
const float TOWER[9] = float[](
    4600.0, 5600.0, 5400.0, 4900.0, 4700.0, 5000.0, 5200.0, 3900.0, 0.0);

// O tyle najdalej kłęby wystają poza zarys, m. Mniej ucinałoby je równo.
const float TOWER_LUMPS = 4500.0;

// Ile miejsca zajmuje wieża, jak cloudCover.
float stormTower(Weather weather, vec3 q, float level, float pixel) {
    if (weather.cell.w <= 0.0) return 0.0;
    float at = clamp(level, 0.0, 0.999) * 8.0;
    int below = int(at);
    float radius = mix(
        TOWER[below], TOWER[below + 1], smoothstep(0.0, 1.0, at - below));
    vec2 place = stormPlace(weather, q);
    place.x -= STORM_LEAN * level * level;
    float apart = length(place);
    if (apart > radius + TOWER_LUMPS) return 0.0;
    // Wieża to kilka zrośniętych kłębów, a nie walec.
    float lumps = 5200.0 * (cloudNoise(TURNED * q / 11000.0).r - 0.5)
        + 2600.0 * (faded(
            cloudNoise(TILTED * q / 4700.0).r, 0.5, 2300.0, pixel) - 0.5);
    return clamp(0.3 + (radius - apart + lumps) / 1700.0, 0.0, 1.35)
        * smoothstep(0.0, 0.03, level);
}

// Wysokość szczytu chmur nad ich podstawą, 0..1 grubości warstwy.
float cloudCeiling(Body body, Weather weather) {
    float heaped = mix(
        SMALL_CUMULUS, LARGE_CUMULUS,
        weather.tall * smoothstep(0.0, 0.8, weather.coverage));
    float sheet = mix(SHEET, RAIN_SHEET, weather.rain);
    return min(
        mix(heaped, sheet, weather.layered)
            / (body.cloudTop - body.cloudBottom), 1.0);
}

// Wysokość w warstwie chmur: 0 podstawa, 1 szczyt.
float cloudLevel(Body body, vec3 p) {
    return (length(p) - body.radius - body.cloudBottom)
        / (body.cloudTop - body.cloudBottom);
}

// Z daleka nie widać pojedynczych chmur, tylko to, jaką część nieba
// zakrywają. Taka jest więc średnia gęstość całej warstwy.
float mergedClouds(
    Body body, Weather weather, float level, float ceiling
) {
    // Cieńszej warstwy długie kroki z orbity by nie trafiły.
    float thick = max(ceiling, 0.35);
    float covered = 0.95 * smoothstep(0.02, 1.0, weather.coverage);
    float depth = body.cloudExtinction * thick
        * (body.cloudTop - body.cloudBottom);
    float up = level / thick;
    float profile = smoothstep(0.0, 0.1, up) * smoothstep(1.0, 0.4, up);
    return -log(1.0 - covered) / (0.65 * depth) * profile;
}

// Rzeźba wierzchu chmur widziana z daleka, 0..1: gęste miejsca mapy stoją
// wyżej, a szum dorysowuje na nich kłęby mniejsze niż punkt mapy.
float cloudRelief(Body body, vec3 q, float pixel) {
    // Fale wygięte większymi falami: równe wyglądałyby jak faktura tkaniny.
    float bend = fractalNoise(TURNED * q, 210000.0, 2, pixel);
    vec3 bent = TILTED * q + 60000.0 * vec3(bend, -bend, 0.6 * bend);
    float folds = fractalNoise(bent, 83000.0, 4, pixel);
    float covered = hasCloudMap(body) ? cloudMap(body, q, pixel).a : 0.5;
    // Pasma szerokie na setki kilometrów widać nawet przy horyzoncie, gdzie
    // drobniejsze fale już wygasły.
    float bands = fractalNoise(
        bent.zxy * vec3(1.0, 1.0, 2.2), 620000.0, 2, pixel);
    return covered * clamp(
        0.62 + 0.85 * folds + 0.6 * bend + 0.8 * bands, 0.0, 1.2);
}

// Ile światła pada na wierzch chmur widzianych z daleka: 1 na płaskim,
// więcej na stokach do gwiazdy, mniej na odwróconych i w dolinach. Osobnych
// chmur wtedy nie ma, więc same nie rzucą na siebie cienia.
const float RELIEF_HEIGHT = 15000.0;     // m, od doliny do szczytu

float reliefLight(Body body, vec3 q, float pixel) {
    float seen = smoothstep(250.0, 1200.0, pixel);
    if (seen <= 0.0) return 1.0;
    vec3 up = normalize(q);
    vec3 star = upwind(body, body.toStar);
    float high = max(dot(up, star), 0.15);
    vec3 aside = star - up * dot(up, star);
    float slant = length(aside);
    float reach = max(3.0 * pixel, 5000.0);
    float here = cloudRelief(body, q, pixel);
    float there = cloudRelief(
        body, q + aside / max(slant, 1e-3) * reach, pixel);
    float slope = (there - here) * RELIEF_HEIGHT / reach;
    float light = 1.0 - slope * min(slant / high, 2.5);
    return mix(
        1.0, clamp(light, 0.35, 1.25)
            * mix(0.38, 1.0, smoothstep(0.10, 0.85, here)), seen);
}

// Chmura to gładka bryła z mapy pogody i krzywej swojego typu. Jeden szum
// rozwiewa jej brzeg, ale tylko do pewnej głębokości, więc środek zostaje
// zwarty. Szum to głównie gładkie fale: same kłęby wyglądałyby jak kulki.
const float BODY_WAVE = 2900.0;         // fale po 725, 360 i 180 m
const float DRIFT_WAVE = 1500.0;        // 190, 94 i 47 m
const float WISP_WAVE = 390.0;          // 49, 24 i 12 m
const float CURL_WAVE = 640.0;          // kłęby po 107, 49 i 23 m
const float STIRRED = 130.0;            // m, zawirowania

// Jak głęboko sięga rozwiewanie: 1 to cała bryła.
const float HEAP_ERODED = 0.90;
const float SHEET_ERODED = 0.65;
const float TOWER_ERODED = 0.95;

// Na jakiej drodze w głąb gęstość rośnie od zera do pełnej. Długa daje
// mgiełkę, przez którą widać niebo, a krótka twardą skorupę.
const float SOFTNESS = 0.80;

// Gęstość typów względem małego cumulusa.
const float TALL_DENSITY = 0.65;
const float SHEET_DENSITY = 0.4;
const float RAIN_DENSITY = 1.0;

// Jak głęboko w gładkiej bryle leżała ostatnia próbka cloudDensity: 0 na
// brzegu, 1 w środku. Od tego zależy, ile światła dochodzi tam z boków.
float cloudDepth = 0.0;

// Czy ostatnia próbka cloudDensity leżała w zasięgu chmury, choćby między
// jej strzępami.
bool cloudClose = false;

// Mapa pogody: o ile to miejsce przekracza próg zachmurzenia. Ujemne poza
// chmurami, a najwięcej w środku skupiska. x to pojedyncze kłęby, a y samo
// skupisko, bez podziału na kłęby.
vec2 cloudExcess(Body body, vec3 q, Weather weather, float pixel) {
    vec3 onBase = q * ((body.radius + body.cloudBottom) / length(q));
    float broad = textureLod(
        noiseVolume,
        TURNED * onBase / BROAD_WAVE + body.weatherAge * SHAPE_PACE, 0.0).b;
    // Zwarte kłęby co 1800 m, a wokół nich mniejsze co 830 i 390 m.
    float cells = faded(
        cloudNoise(TILTED * onBase / HEAP_WAVE + 0.2 * broad).g,
        PUFF_MEAN, 14000.0, pixel) - PUFF_MEAN;
    float sharpness = clamp(1.5 - pixel / 900.0, 0.0, 1.0);
    float mixed = 0.5 + 2.4 * (broad - 0.5) * sharpness;
    return clamp(vec2(mixed + CELLS * cells, mixed), 0.0, 1.0)
        - 1.0 + weather.coverage;
}

// Krzywe typów chmur: jaką część miejsca chmura zajmuje.
// Powyżej 1 zrasta się w litą bryłę.
// up to wysokość w samej chmurze: 0 podstawa, 1 najwyższy szczyt.
float cloudCover(Weather weather, float up, vec2 excesses) {
    float excess = excesses.x;
    // Para skrapla się na jednej wysokości, więc podstawa jest płaska, ale
    // nie ucięta nożem.
    float base = smoothstep(0.0, 0.16, up);

    // Cumulus: szeroki dół i coraz węższe wieże. Wysokość bierze się
    // z wielkości: ku brzegowi opada do zera, a wysoko rosną tylko środki
    // dużych skupisk. Inaczej małe chmury stoją jak słupy i ściany.
    float strength = clamp(0.35 + 1.9 * excess, 0.0, 1.0);
    float grouped = smoothstep(-0.15, 0.40, excesses.y);
    float height = mix(0.30, 1.0, smoothstep(0.1, 0.9, strength))
        * mix(mix(0.6, 0.2, weather.tall), 1.0, grouped);
    float narrowing = min(up / height, 1.0);
    // Mały to kopuła na płaskiej podstawie, a wyrośnięty trzyma szerokość
    // prawie do szczytu i dopiero tam się zamyka.
    float small = 1.0 - narrowing * narrowing;
    float grown = (1.0 - 0.60 * narrowing)
        * smoothstep(1.0, 0.45, narrowing);
    float heap = 1.03 * smoothstep(0.0, 0.5, strength)
        * mix(small, grown, weather.tall);
    float sheet = clamp(0.75 + 1.6 * excess, 0.0, 1.3)
        * smoothstep(1.0, 0.45, up);
    return base * mix(heap, sheet, weather.layered);
}

// Szum, który rozwiewa brzeg chmury, 0..1. Fale krótsze niż piksel wygasają
// do średniej.
float cloudErosion(vec3 q, float pixel, float puffy, bool detailed) {
    float noise = cloudNoise(TURNED * q / BODY_WAVE).r - 0.5;
    vec2 drift = textureLod(
        noiseVolume, TILTED * q.yzx / DRIFT_WAVE, 0.0).ba - 0.5;
    noise = 0.62 * noise + 1.1 * drift.x * smoothstep(120.0, 60.0, pixel)
        + 0.8 * drift.y * smoothstep(60.0, 30.0, pixel);
    if (detailed && pixel < 30.0) {
        vec2 wisps = textureLod(
            noiseVolume, TURNED * q.zxy / WISP_WAVE, 0.0).ba - 0.5;
        noise += 0.45 * wisps.x * smoothstep(30.0, 15.0, pixel)
            + 0.45 * wisps.y * smoothstep(14.0, 7.0, pixel);
    }
    if (detailed && puffy > 0.0 && pixel < 60.0)
        noise += 0.30 * puffy * smoothstep(60.0, 30.0, pixel)
            * (cloudNoise(TILTED * q / CURL_WAVE).g - PUFF_MEAN);
    return clamp(0.5 + noise, 0.0, 1.0);
}

// Zasięg kowadła burzy, m: z wiatrem, pod wiatr i w poprzek.
const float ANVIL_AHEAD = 34000.0;
const float ANVIL_BEHIND = 17000.0;
const float ANVIL_ASIDE = 21000.0;

// Miejsce w kowadle: długość 0 to jego środek, a 1 brzeg.
vec2 anvilPlace(Weather weather, vec3 q) {
    vec2 place = stormPlace(weather, q) - vec2(STORM_LEAN, 0.0);
    return place
        / vec2(place.x > 0.0 ? ANVIL_AHEAD : ANVIL_BEHIND, ANVIL_ASIDE);
}

// Niskie chmury i burzowe wieże; gęstość jak cloudDensity.
float lowClouds(
    Body body, vec3 p, Weather weather, float pixel, bool detailed
) {
    cloudClose = false;
    float level = cloudLevel(body, p);
    if (level <= 0.0 || level >= 1.0) return 0.0;
    bool stormNear = weather.cell.w > 0.0;
    float merged = smoothstep(250.0, 1200.0, pixel);
    vec3 q = upwind(body, p);
    // Z orbity burza to po prostu gęste miejsce. Jej własny kształt długie
    // kroki trafiałyby na przemian i zostawałoby ziarno.
    if (stormNear && merged > 0.0) {
        float ragged = 1.6 * fractalNoise(q, 41000.0, 3, pixel);
        weather.coverage = max(weather.coverage, 0.95 * smoothstep(
            1.0, 0.2, length(anvilPlace(weather, q)) + ragged));
    }
    float ceiling = cloudCeiling(body, weather);
    float up = level / ceiling;
    float haze = merged * mergedClouds(body, weather, level, ceiling);
    if (merged >= 1.0 || !stormNear && weather.coverage <= 0.0)
        return haze;

    float cover = up < 1.0
        ? cloudCover(weather, up, cloudExcess(body, q, weather, pixel))
        : 0.0;
    float tower = stormTower(weather, q, level, pixel);
    bool towering = tower > cover;
    if (towering) {
        cover = tower;
        up = level;
        weather.tall = 1.0;
        weather.layered = 0.0;
    }
    if (cover <= 0.04) return haze;
    cloudClose = true;

    // Zawirowania gną brzeg, najmocniej przy podstawie.
    vec2 stirred = textureLod(noiseVolume, q / 2300.0, 0.0).ba - 0.5;
    q += STIRRED * (1.0 - 0.5 * smoothstep(0.0, 0.4, up))
        * vec3(stirred, stirred.x - stirred.y);

    float eroded = towering
        ? TOWER_ERODED : mix(HEAP_ERODED, SHEET_ERODED, weather.layered);
    // Kłęby widać tylko z wierzchu wyrośniętych chmur.
    float puffy = weather.tall * smoothstep(0.1, 0.5, up);
    // Im większa chmura, tym większe jej kłęby; z drobnych wyszedłby popcorn.
    // Skala musi być stała: płynna rozciągałaby wzór w smugi.
    float scale = towering ? 2.4 : 1.25;
    float kept = cloudErosion(q / scale, pixel / scale, puffy, detailed);
    // Same wielkie kłęby wyglądałyby z bliska jak gips.
    if (towering && detailed && pixel < 60.0)
        kept = mix(kept, cloudErosion(
            q.zxy / 0.8, pixel / 0.8, puffy, true),
            0.5 * smoothstep(60.0, 25.0, pixel));
    float inside = cover - eroded * (1.0 - kept);
    if (inside <= 0.0) return haze;
    cloudDepth = clamp(cover, 0.0, 1.0);

    float water = mix(
        mix(1.0, TALL_DENSITY, weather.tall),
        mix(SHEET_DENSITY, RAIN_DENSITY, weather.rain), weather.layered);
    // Ku górze kropli przybywa, więc szczyty są białe, a podstawy mgliste.
    water *= mix(0.45, 1.0, smoothstep(0.0, 0.40, up));
    float filled = clamp(inside / SOFTNESS, 0.0, 1.0);
    return mix(pow(filled, 2.0) * water, haze, merged);
}

// Średnie piętro, m nad gruntem: altocumulus, ławice drobnych kłębków.
const float MIDDLE_BASE = 4300.0;
const float MIDDLE_THICK = 380.0;
const float MIDDLE_WAVE = 1700.0;       // kłębki co 280 m
const float MIDDLE_DENSITY = 0.5;

float middleClouds(
    Body body, vec3 q, Weather weather, float level, float pixel
) {
    // Z orbity długie kroki by jej nie trafiły, więc jest grubsza i rzadsza.
    float thicker = mix(1.0, 4.0, smoothstep(100.0, 600.0, pixel));
    float up = (mix(body.cloudBottom, body.cloudTop, level) - MIDDLE_BASE)
        / (MIDDLE_THICK * thicker);
    if (up <= 0.0 || up >= 1.0) return 0.0;
    cloudClose = true;
    float patches = faded(
        cloudNoise(TILTED * q / 21000.0).r, 0.5, 5000.0, pixel);
    float ragged = faded(
        cloudNoise(TURNED * q.yzx / 5200.0).r, 0.5, 2600.0, pixel);
    float solid = 0.5 + 1.8 * (patches - 0.5) + 1.3 * (ragged - 0.5)
        + weather.middle - 1.0;
    if (solid <= 0.0) return 0.0;
    // Rzędy z fal powietrza, a w nich osobne kłębki.
    float bend = cloudNoise(q / 9000.0).r;
    float rows = faded(
        0.5 + 0.5 * sin(dot(q, vec3(0.62, 0.55, 0.56)) / 130.0
            + 14.0 * bend), 0.5, 800.0, pixel);
    float cell = PUFF_MEAN + 2.8 * (faded(
        cloudNoise(TURNED * q / MIDDLE_WAVE).g, PUFF_MEAN, 380.0, pixel)
        - PUFF_MEAN) + 0.35 * (rows - 0.5);
    if (pixel < 24.0)
        cell += 1.1 * (textureLod(
            noiseVolume, TILTED * q / DRIFT_WAVE, 0.0).b - 0.5);
    float profile = smoothstep(0.0, 0.35, up) * smoothstep(1.0, 0.45, up);
    float inside = cell - 0.35 * (1.0 - profile)
        - mix(1.15, 0.52, smoothstep(0.0, 0.80, solid));
    // Gdy kłębków już nie widać, zostaje ich średnia: miękka zasłona,
    // a nie płytki o ostrym obrysie.
    float filled = mix(
        0.16 * profile * smoothstep(0.0, 1.0, solid),
        clamp(inside / 0.5, 0.0, 1.0),
        clamp(2.0 - pixel / 25.0, 0.0, 1.0));
    return MIDDLE_DENSITY * filled / thicker;
}

// Kowadło burzy: lód rozlany pod tropopauzą, daleko z wiatrem, a krótko pod
// wiatr. Przy wieży gruby, ku brzegowi coraz cieńszy i postrzępiony
// w promieniste włókna. Wymiary w metrach i ułamkach warstwy chmur.
const float ANVIL_DENSITY = 0.6;
const float ANVIL_ERODED = 0.52;
const float MAMMA_WAVE = 5200.0;        // wymiona co 860 m
const float MAMMA_DROOP = 0.07;         // i jak nisko zwisają

float anvil(
    vec3 q, Weather weather, float level, float pixel, bool detailed
) {
    if (level <= 0.55 || level >= 0.95) return 0.0;
    vec2 scaled = anvilPlace(weather, q);
    float apart = length(scaled);
    if (apart >= 1.3) return 0.0;
    cloudClose = true;
    // Szum zależny głównie od kierunku daje włókna biegnące od wieży.
    vec2 toward = scaled / max(apart, 0.01);
    float fibres = cloudNoise(vec3(1.1 * toward, 0.10 * apart)).r - 0.5;
    float folds = faded(
        cloudNoise(TURNED * q / 15000.0).r, 0.5, 6000.0, pixel) - 0.5;
    apart += apart * (0.12 * folds
        + 0.40 * fibres * smoothstep(0.45, 1.0, apart));

    // Spód opada ku wieży jak kielich i zwisa z niego kilka wymion.
    float mamma = faded(
        cloudNoise(TILTED * q / MAMMA_WAVE).g, PUFF_MEAN, 860.0, pixel)
        - PUFF_MEAN;
    float lower = mix(0.58, 0.80, smoothstep(0.16, 0.60, apart))
        + 0.07 * smoothstep(0.5, 1.0, apart) + 0.03 * folds
        - MAMMA_DROOP * mamma * smoothstep(1.0, 0.4, apart);
    float upper = 0.935 - 0.02 * apart;
    float rim = smoothstep(1.05, 0.30, apart);
    // Z orbity zastępuje je gęstsza mapa, jak w lowClouds.
    float solid = rim * smoothstep(1200.0, 250.0, pixel)
        * smoothstep(lower, lower + 0.05, level)
        * smoothstep(upper, upper - 0.05, level);
    if (solid <= 0.0) return 0.0;
    // Lód rozwiewa się jak reszta chmur, tylko większymi strzępami.
    float kept = cloudErosion(q / 2.2, pixel / 2.2, 0.4, detailed);
    float inside = max(solid - ANVIL_ERODED * (1.0 - kept), 0.0);
    return ANVIL_DENSITY * smoothstep(0.0, 0.7, inside);
}

// Gęstość 0..1. Szczegóły drobniejsze niż piksel (m) wygasają do średniej.
float cloudDensity(
    Body body, vec3 p, Weather weather, float pixel, bool detailed
) {
    float density = lowClouds(body, p, weather, pixel, detailed);
    if (weather.middle <= 0.02 && weather.cell.w <= 0.0) return density;
    float level = cloudLevel(body, p);
    if (level <= 0.0 || level >= 1.0) return density;
    vec3 q = upwind(body, p);
    float high = max(
        weather.middle > 0.02
            ? middleClouds(body, q, weather, level, pixel) : 0.0,
        weather.cell.w > 0.0
            ? anvil(q, weather, level, pixel, detailed) : 0.0);
    if (high > density) cloudDepth = 0.6;
    return max(density, high);
}

// Najwyższe miejsce, do którego sięgają chmury rzucające cień, 0..1.
float cloudRoof(Body body, Weather weather) {
    return weather.cell.w > 0.0 ? 1.0 : cloudCeiling(body, weather);
}
