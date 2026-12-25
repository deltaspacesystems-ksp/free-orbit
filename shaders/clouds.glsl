// Długości fal szumu, m. Kształt składa się z dwóch o niewspółmiernych
// długościach i różnych obrotach; sam jeden powtarzałby się co kilka
// kilometrów i było to widać.
const float SHAPE_WAVE = 7600.0;
const float BROAD_WAVE = 20900.0;

// Ile wzór rozciąga się w pionie. Bez tego chmura mogłaby wisieć bez
// podstawy, a prawdziwa rośnie słupem od poziomu skraplania.

// Grubość chmur, m: mały i wyrośnięty cumulus, warstwa i warstwa deszczowa.
// Burzowa sięga tropopauzy, czyli cloudTop.
const float SMALL_CUMULUS = 1900.0;
const float LARGE_CUMULUS = 5400.0;
const float SHEET = 800.0;
const float RAIN_SHEET = 3600.0;

// O ile długości fali na godzinę szum przesuwa się, zmieniając pogodę
// i kształt chmur. Wielokrotności 0.001, jak WeatherPeriod w SceneData.cs.
const float WEATHER_PACE = 0.25;
const float SHAPE_PACE = 1.5;

// Prognoza wokół platformy, jak Forecast.cs.
const int CLEAR = 1;
const int CUMULUS = 2;
const int SHEETS = 3;
const int RAINY = 4;
const int STORMY = 5;
const float FORECAST_HOLDS = 60000.0;       // m od platformy
const float FORECAST_ENDS = 140000.0;

// Od tego promienia pogoda układa się w wielkie niże, m.
const float LARGE_BODY = 3e6;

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
};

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

// Pogoda zamówiona w menu. nearby to odchylenie pokrycia w tej okolicy,
// a apart odległość od platformy, m.
Weather plannedWeather(
    int forecast, float nearby, float tall, float patches, float apart
) {
    if (forecast == CLEAR) return Weather(0.0, 0.0, 0.0, 0.0, 0.0);
    if (forecast == CUMULUS)
        return Weather(clamp(0.30 + nearby, 0.0, 0.75), tall, 0.0, 0.0, 0.0);
    if (forecast == SHEETS)
        return Weather(
            clamp(0.80 + 0.5 * nearby, 0.0, 0.95), 0.0, 1.0, 0.0, 0.0);
    if (forecast == RAINY)
        return Weather(
            1.2, 0.0, 1.0, 0.0, clamp(0.55 + nearby, 0.15, 1.0));
    // Jedna komórka burzowa zawsze stoi tuż obok platformy.
    float cell = smoothstep(
        0.52, 0.78, patches + 0.6 * exp(-apart * apart / 5e8));
    return Weather(0.45 + 0.8 * cell, 1.0, 0.0, cell, cell);
}

Weather between(Weather a, Weather b, float part) {
    return Weather(
        mix(a.coverage, b.coverage, part),
        mix(a.tall, b.tall, part),
        mix(a.layered, b.layered, part),
        mix(a.storm, b.storm, part),
        mix(a.rain, b.rain, part));
}

// Pogoda wokół średniego pokrycia; q już po wietrze, pixel w metrach.
Weather weatherAt(Body body, vec3 q, float pixel) {
    vec2 groups = cloudNoise(
        q.yzx / 83000.0 + body.weatherAge * WEATHER_PACE);
    groups.r = faded(groups.r, 0.5, 83000.0, pixel);
    groups.g = faded(groups.g, 0.6, 83000.0, pixel);
    float patches = faded(
        cloudNoise(TILTED * q / 31000.0).r, 0.5, 31000.0, pixel);
    float fronts = body.radius > LARGE_BODY
        ? 2.3 * stormSystems(q, pixel)
        : 0.64 * (cloudNoise(q / (0.7625 * body.radius)).r - 0.5);
    float nearby = 0.56 * (groups.r - 0.5) + 0.4 * (patches - 0.5)
        + 0.64 * (groups.g - 0.6);
    float tall = smoothstep(0.3, 0.9, groups.r);

    // Fronty niosą warstwy, a kłęby rosną między nimi. Gdzie jest ich
    // najwięcej, z warstw pada, a z kłębów robi się burza.
    float coverage = clamp(
        body.cloudCoverage + cloudBand(body, q) + fronts + nearby,
        0.0, 1.0);
    float layered = smoothstep(0.05, 0.30, fronts + 0.3 * (0.5 - groups.r));
    float storm = smoothstep(0.80, 1.0, coverage)
        * smoothstep(0.35, 0.8, tall) * (1.0 - layered);
    float rain = max(
        storm, 0.8 * layered * smoothstep(0.9, 1.0, coverage));
    // Pogodne niebo jest puste: bez tego wisiałyby na nim pojedyncze kłębki
    // bez podstawy, podobne do waty.
    coverage *= smoothstep(0.18, 0.46, coverage);
    Weather found = Weather(coverage, tall, layered, storm, rain);
    if (body.forecast <= 0.0) return found;

    float apart = length(q - upwind(
        body, body.up * (body.radius + body.altitude) + body.pad));
    float natural = smoothstep(FORECAST_HOLDS, FORECAST_ENDS, apart);
    if (natural >= 1.0) return found;
    int first = int(body.forecast);
    Weather planned = plannedWeather(first, nearby, tall, patches, apart);
    float turned = body.forecast - float(first);
    if (turned > 0.0)
        planned = between(
            planned,
            plannedWeather(first + 1, nearby, tall, patches, apart), turned);
    return between(planned, found, natural);
}

// Wysokość szczytu chmur nad ich podstawą, 0..1 grubości warstwy.
float cloudCeiling(Body body, Weather weather) {
    float heaped = mix(
        SMALL_CUMULUS, LARGE_CUMULUS, weather.tall * weather.coverage);
    float sheet = mix(SHEET, RAIN_SHEET, weather.rain);
    float top = min(
        mix(heaped, sheet, weather.layered)
            / (body.cloudTop - body.cloudBottom), 1.0);
    return mix(top, 1.0, smoothstep(0.25, 0.7, weather.storm));
}

// Wysokość w warstwie chmur: 0 podstawa, 1 szczyt.
float cloudLevel(Body body, vec3 p) {
    return (length(p) - body.radius - body.cloudBottom)
        / (body.cloudTop - body.cloudBottom);
}

// Z daleka nie widać pojedynczych chmur, tylko to, jaką część nieba
// zakrywają. Taka jest więc średnia gęstość całej warstwy.
float mergedClouds(Body body, Weather weather, float level) {
    float covered = 0.94 * smoothstep(0.4, 1.05, weather.coverage);
    float depth = body.cloudExtinction * (body.cloudTop - body.cloudBottom);
    float profile = smoothstep(0.0, 0.1, level)
        * smoothstep(0.7, 0.2, level);
    return -log(1.0 - covered) / (0.35 * depth) * profile;
}

// Chmura powstaje z dwóch rzeczy: gładkiego zachmurzenia, które maleje od
// podstawy ku szczytowi, i kulistych kłębów, które wgryzają się w nie głęboko.
// Gaz jest rzadki, ale brzeg ostry, więc światło wchodzi do środka.
const float BULGE_WAVE = 5200.0;        // kłęby po 870, 400 i 190 m
const float PUFF_WAVE = 1130.0;         // 190, 87 i 40 m
const float CURL_WAVE = 236.0;          // 39, 18 i 8 m
const float PUFF_MEAN = 0.55;           // średnia wartość szumu komórkowego
const float ERODED = 0.68;              // jak głęboko wgryzają się kłęby
const float HEAP_EDGE = 0.07;
const float SHEET_EDGE = 0.35;

// Jak głęboko między kłębami leżała ostatnia próbka cloudDensity: 0 na
// szczycie kłębu, 1 na dnie szczeliny.
float cloudCrease = 0.0;

// O ile to miejsce na mapie przekracza próg zachmurzenia: 0 na brzegu
// chmury, a najwięcej w jej środku. Wysokość przesuwa wzór, bo wiatr pochyla
// wieże; bez tego stałyby jak słupy.
float cloudExcess(Body body, vec3 q, Weather weather, float pixel) {
    float bottom = body.radius + body.cloudBottom;
    float height = length(q) - bottom;
    vec3 onBase = q * (bottom / length(q))
        + height * vec3(0.45, -0.30, 0.38)
        + 260.0 * sin(height / 410.0 + q.yzx / 900.0);
    vec2 broad = cloudNoise(
        TURNED * onBase / BROAD_WAVE + body.weatherAge * SHAPE_PACE);
    float near = cloudNoise(
        TILTED * onBase / SHAPE_WAVE + 0.3 * vec3(broad, broad.r)).r;
    float sharpness = clamp(1.5 - pixel / 900.0, 0.0, 1.0);
    // Średnia dwóch szumów jest bliżej środka niż każdy z nich, więc 1.35
    // oddaje pełny zakres 0..1.
    float mixed = 0.5
        + 1.35 * mix(broad.r - 0.5, near - 0.5, 0.5) * sharpness;
    return mixed - 1.0 + weather.coverage;
}

// Zachmurzenie na wysokości level, 0..1. Kłęby mają płaską podstawę, bo para
// skrapla się na jednej wysokości, a im wyżej, tym są węższe.
float cloudCover(Body body, Weather weather, float level, float excess) {
    float top = cloudCeiling(body, weather);
    float up = level / top;
    float base = smoothstep(0.0, 0.06, up);
    float heap = clamp(excess * 2.4 + 0.18, 0.0, 1.0) * (1.0 - up);
    float sheet = clamp(excess * 2.0 + 0.35, 0.0, 1.0)
        * smoothstep(1.0, 0.5, up);
    float cover = base * mix(heap * 1.12, sheet, weather.layered);
    // Burzowa wieża nie zwęża się, a pod tropopauzą rozpływa się w kowadło.
    float tower = clamp(excess * 2.4, 0.0, 1.0) * base
        * smoothstep(1.0, 0.9, level);
    float anvil = 0.9 * smoothstep(0.72, 0.84, level)
        * smoothstep(0.96, 0.88, level);
    return mix(cover, max(tower, anvil), weather.storm);
}

// Gęstość 0..1. Szczegóły drobniejsze niż piksel (m) wygasają do średniej.
float cloudDensity(
    Body body, vec3 p, Weather weather, float pixel, bool detailed
) {
    float level = cloudLevel(body, p);
    if (level <= 0.0 || level >= 1.0) return 0.0;
    float merged = smoothstep(250.0, 1200.0, pixel);
    float haze = merged * mergedClouds(body, weather, level);
    if (merged >= 1.0 || weather.coverage <= 0.0) return haze;

    vec3 q = upwind(body, p);
    float cover = cloudCover(
        body, weather, level, cloudExcess(body, q, weather, pixel));
    // Najwyższy kłąb nie urośnie w tak rzadkim zachmurzeniu.
    if (cover <= 0.04) return haze;

    vec3 warped = q + 90.0 * sin(q.zxy / 610.0);
    float puffs = faded(
        cloudNoise(warped / BULGE_WAVE).g, PUFF_MEAN, 870.0, pixel);
    if (detailed && pixel < 90.0) {
        float near = cloudNoise(warped.zxy / PUFF_WAVE).g - PUFF_MEAN;
        puffs += 0.33 * near * smoothstep(90.0, 45.0, pixel);
        if (pixel < 18.0)
            puffs += 0.11 * smoothstep(18.0, 9.0, pixel)
                * (cloudNoise(q.yzx / CURL_WAVE).g - PUFF_MEAN);
    }
    cloudCrease = clamp(1.0 - puffs, 0.0, 1.0);
    float eroded = mix(ERODED, 0.45, weather.layered);
    float inside = cover - eroded * (1.0 - puffs);
    if (inside <= 0.0) return haze;

    // Kowadło to już lód, prawie przezroczysty.
    float water = mix(1.0, 0.3, weather.storm * smoothstep(0.7, 0.88, level));
    float edge = mix(HEAP_EDGE, SHEET_EDGE, weather.layered);
    return mix(clamp(inside / edge, 0.0, 1.0) * water, haze, merged);
}
