const float LONGEST_MARCH = 110000.0;       // m
const float SHORTEST_STEP = 10.0;           // m, w chmurze
const float SHORTEST_CLOSE = 24.0;          // m, między strzępami
const float USUAL_STEPS = 72.0;             // jak CloudSteps w Game.cs
const float SHEET_STEP = 2.5;               // w gładkiej warstwie
const float DEEP_STEP = 2.0;                // za tym, co widać z wierzchu
const float SKIN_STEP = 0.5;                // na samym brzegu
const int EDGE_TRIES = 4;                   // połowień przy szukaniu brzegu
const float CLOSE_STEP = 0.8;               // i między strzępami
const float SAME_WEATHER = 450.0;           // m, tyle pogoda się nie zmienia
const float SAME_FARTHER = 0.03;            // a dalej taka część odległości
const int LIGHT_STEPS = 6;
const float DIM = 0.45;         // tyle przechodzi tam, gdzie zaczyna się głąb
// O ile mocniej chmura zatrzymuje światło gwiazdy niż wzrok: brzegi są
// wtedy miękkie, a kłęby nadal rzucają na siebie wyraźne cienie.
const float SHADED = 3.0;
const float THICKEST_STEP = 0.55;
// Jak szybko chmura pochłania światło, które w niej błądzi, i ile go jest.
// Ubywa go powoli, ale bez końca: strona od słońca przechodzi w cień
// łagodnie, zamiast świecić cała jednakowo.
const float WANDER_LOSS = 1.3;
const float WANDER_SHINE = 2.5;
const float CLOUD_SKY = 0.22;   // tyle nieba widzi przeciętny brzeg chmury

// Światło gwiazdy, które doszło przez grubość optyczną depth i skręciło
// w stronę kamery: raz odbite oraz błądzące.
float cloudGlow(float depth, float turn) {
    float wandered = WANDER_SHINE / (1.0 + WANDER_LOSS * depth)
        * mix(henyey(-0.15, turn), henyey(0.35, turn), 0.6);
    return 0.5 * exp(-depth) * mieGlow(turn) + wandered;
}

// Rozmiar piksela chmur w odległości at, m. Jedna klatka ma niższą
// rozdzielczość niż reszta sceny.
float cloudPixel(float at) {
    return at * scene.pixelAngle * pass.sceneUsed.y / pass.volumeUsed.y;
}

// Najmniejszy kształt, który warto rysować w odległości at, m. smooth.frag
// składa z klatek obraz ostrzejszy niż jedna z nich, więc leży między
// pikselem chmur a pikselem sceny; drobniejszy zostawiałby ziarno.
float finePixel(float at) {
    return at * scene.pixelAngle
        * sqrt(pass.sceneUsed.y / pass.volumeUsed.y);
}

// Odcinek promienia w warstwie chmur; pusty, gdy to <= from.
void cloudSegment(
    Body body, vec3 ray, float limit, out float from, out float to
) {
    float topEntry, topLeave, bottomEntry, bottomLeave;
    from = 0.0;
    to = 0.0;
    if (body.cloudExtinction <= 0.0) return;
    if (!hitSphere(body, body.cloudTop, ray, topEntry, topLeave)) return;
    if (topLeave <= 0.0) return;
    from = max(topEntry, 0.0);
    to = min(topLeave, limit);
    if (hitSphere(body, body.cloudBottom, ray, bottomEntry, bottomLeave)) {
        bool cameraBelow = body.altitude < body.cloudBottom;
        if (cameraBelow) from = max(from, bottomLeave);
        else if (bottomEntry > 0.0) to = min(to, bottomEntry);
    }
    to = min(to, from + LONGEST_MARCH);
}

// Gęstość na drodze światła od gwiazdy do punktu p, razy metry. Liczona z
// gładkiej bryły: światło błądzi w chmurze setki metrów, więc cienie małych
// kłębków się rozmywają. Policzone z każdego osobno robiły na chmurze plamy.
// deep oszczędza w głębi chmury: połowa próbek, każda na dwa razy dłuższym
// (w skali logarytmicznej) odcinku. shift rozmywa granice między próbkami,
// ale tylko trochę: każdy piksel losuje inny i zostawałaby po nim kratka.
float cloudAlongLight(
    Body body, vec3 p, Weather weather, float pixel, float shift, bool deep
) {
    float sum = 0.0;
    float reach = deep ? 40.0 : 18.0;
    float growth = deep ? 4.84 : 2.2;
    float moved = 0.95 + 0.1 * shift;
    for (int i = 0; i < (deep ? LIGHT_STEPS / 2 : LIGHT_STEPS); i++) {
        vec3 probe = p + body.toStar * reach * moved;
        // Najbliższe kłęby rzucają cień ze szczegółami: bez tego
        // powierzchnia chmury wygląda jak wosk.
        sum += cloudDensity(body, probe, weather, pixel, i < 2 && !deep)
            * reach;
        reach *= growth;
    }
    return sum;
}

// Długość kroku: drobna blisko kamery, a z orbity podzielona po równo.
// Im większy piksel (m), tym mniej kroków wystarcza. Zależy tylko od
// miejsca, a nie od numeru próbki: inaczej próbki sąsiednich klatek raz by
// się nakładały, a raz zostawiały luki, widoczne jako poziome linie.
float cloudStep(float at, float span) {
    float parts = mix(18.0, 9.0, smoothstep(20.0, 90.0, cloudPixel(at)));
    float finer = USUAL_STEPS / float(scene.cloudSteps);
    float shortest = SHORTEST_STEP * finer;
    return clamp(
        at * 0.015 * finer, shortest, max(span / parts * finer, shortest));
}

// Krok w czystym powietrzu, m; stride to krok w chmurze w tym miejscu.
// gap to metry, na których na pewno nic nie ma.
float emptyStep(float stride, float gap) {
    float finer = USUAL_STEPS / float(scene.cloudSteps);
    return max(gap, max(stride * CLOSE_STEP, SHORTEST_CLOSE * finer));
}

// Brzeg chmury między pustym miejscem clear a trafionym cloudy, m.
float cloudEdge(
    Body body, vec3 center, vec3 ray, Weather weather, float clear,
    float cloudy
) {
    for (int i = 0; i < EDGE_TRIES; i++) {
        float middle = 0.5 * (clear + cloudy);
        float density = cloudDensity(
            body, center + ray * middle, weather, finePixel(middle), true);
        if (density > 0.0) cloudy = middle;
        else clear = middle;
    }
    return cloudy;
}

// Marsz promienia przez warstwę chmur, najdalej do limit. Co jest bliżej niż
// split, trafia do części bliskiej. shift to przesunięcie próbek 0..1.
Medium marchClouds(
    int index, vec3 center, vec3 ray, float limit, float split, float shift
) {
    Body body = scene.bodies[index];
    float from, to;
    cloudSegment(body, ray, limit, from, to);
    if (to <= from) return EMPTY;

    float turn = dot(ray, body.toStar);
    float shade = eclipse(index, ray * from, body.toStar);
    Medium medium = startMarch();
    // Kamera w chmurze widzi mgłę od pierwszych metrów, więc długi krok na
    // początku zamieniałby ją w ziarno.
    float first = cloudStep(from, to - from);
    float at = from + shift * (from > 0.0 ? emptyStep(first, 100.0) : first);
    float clear = from;     // ostatnie puste miejsce
    bool inside = false;
    int missed = 0;
    // Pogoda liczona co kawałek promienia, a między nimi pośrednia. Skokami
    // przesuwałaby brzegi chmur, a losowymi miejscami robiła z nich kratkę.
    float weatherFrom = from;
    float weatherTo = from;
    Weather here = weatherAt(
        body, upwind(body, center + ray * from), finePixel(from));
    Weather ahead = here;
    float relief = 1.0;
    // Zapas dla kamery w środku warstwy: krótkie kroki przy niej zużyłyby
    // wszystkie i daleka burza by zniknęła. Zwykle marsz kończy się dużo
    // wcześniej, a kroki w pustym powietrzu są tanie.
    int most = scene.cloudSteps * 5;
    for (int i = 0; i < most && at < to; i++) {
        float stride = cloudStep(at, to - from);
        float pixel = finePixel(at);
        vec3 p = center + ray * at;
        // Raz, a nie w pętli: ta kończyłaby się dopiero po dogonieniu
        // promienia, a na iPhonie nieskończoność zawiesza kartę.
        if (at > weatherTo) {
            weatherFrom = weatherTo;
            weatherTo += max(
                max(SAME_WEATHER, SAME_FARTHER * at),
                at - weatherFrom);
            here = ahead;
            vec3 q = upwind(body, center + ray * weatherTo);
            ahead = weatherAt(body, q, finePixel(weatherTo));
            relief = reliefLight(body, q, pixel);
        }
        Weather weather = along(
            here, ahead, (at - weatherFrom) / (weatherTo - weatherFrom));
        stride *= mix(1.0, SHEET_STEP, weather.layered)
            * mix(DEEP_STEP, 1.0, smoothstep(0.2, 0.6, medium.through))
            * mix(1.0, SKIN_STEP, smoothstep(0.6, 0.9, medium.through));
        float density = cloudDensity(body, p, weather, pixel, inside);
        float depthInside = cloudDepth;
        float open = cloudSky;
        if (!inside) {
            // Brzeg leży gdzieś w ostatnim długim kroku. Próbki liczone od
            // niego układają się wzdłuż kształtu chmury, więc sąsiednie
            // piksele widzą to samo i nie ma ziarna.
            inside = density > 0.0;
            if (!inside) clear = at;
            at = inside
                ? cloudEdge(body, center, ray, weather, clear, at)
                    + (0.45 + 0.1 * shift) * stride
                : at + emptyStep(stride, cloudGap);
            missed = 0;
            continue;
        }
        if (density <= 0.0) {
            clear = at;
            at += stride;
            inside = ++missed < 3;
            continue;
        }
        missed = 0;

        float level = clamp(cloudLevel(body, p), 0.0, 1.0);
        float sunHeight = dot(normalize(p), body.toStar);
        float altitude = mix(body.cloudBottom, body.cloudTop, level);
        // W dzień chmura jest biała, a przy niskim słońcu ma jego barwę.
        vec3 star = SUN * shade * relief * grayed(
            sunlight(body, altitude, sunHeight),
            mix(0.15, 0.8, smoothstep(0.05, 0.40, sunHeight)));
        bool deep = medium.through < DIM;
        float depth = SHADED * body.cloudExtinction
            * cloudAlongLight(body, p, weather, pixel, shift, deep);
        // Niebo świeci z góry i zagląda do szczelin tym słabiej, im głębiej.
        // Chmura miesza jego barwy, więc jej cienie są tylko sinawe.
        vec3 sky = grayed(skyLight(body, sunHeight), 0.75)
            * open * CLOUD_SKY * mix(1.3, 0.6, depthInside);
        // Grunt odbija część światła z powrotem na podstawę.
        vec3 bounced = star * 0.04 * max(sunHeight, 0.0) * (1.0 - level);
        // Burza jest tak wielka, że do jej szczelin wpada mało światła
        // nawet od strony słońca.
        float reached = mix(1.0, mix(0.45, 1.1, open), weather.storm);
        vec3 light = star * reached * cloudGlow(depth, turn)
            + sky + bounced
            + flashLight(ray * at);

        // Daleko jeden krok przebiłby cały brzeg chmury naraz i trafiał
        // w niego raz tak, raz inaczej: stąd ziarno i twardy obrys.
        // Ograniczony rozkłada brzeg na kilka próbek.
        float taken = density * body.cloudExtinction * stride;
        float passing = exp(-taken / (1.0 + THICKEST_STEP * taken));
        add(medium, light, passing, at, split);
        if (medium.through < OPAQUE) break;
        at += stride;
    }
    return endMarch(medium);
}

// Cienka warstwa lodowych smug wysoko nad resztą; at to jej odległość.
// Zwraca światło i to, ile przechodzi.
vec4 cirrus(int index, vec3 center, vec3 ray, float limit, out float at) {
    Body body = scene.bodies[index];
    float altitude = body.cloudTop + 900.0;
    float entry, leave;
    at = NEVER;
    if (body.cirrus <= 0.0 || !hitSphere(body, altitude, ray, entry, leave))
        return vec4(0.0, 0.0, 0.0, 1.0);
    float hit = body.altitude < altitude ? leave : entry;
    if (hit <= 0.0 || hit >= limit) return vec4(0.0, 0.0, 0.0, 1.0);

    at = hit;
    vec3 p = center + ray * hit;
    vec3 blown = upwind(body, p);
    vec3 q = blown * vec3(1.0, 1.0, 0.45);
    float pixel = finePixel(hit);
    float bend = faded(cloudNoise(q / 90000.0).r, 0.5, 90000.0, pixel);
    // Włókna ciągną się wzdłuż wiatru i wyginają na jego zakrętach. Kształt
    // daje gładka fala, bo komórkowy szum wyglądałby jak kropki.
    vec3 along = vec3(0.35, 1.0, 1.0) * (TURNED * q) + 4000.0 * bend;
    float streaks = 0.5
        + 1.9 * fractalNoise(along, 7000.0, 3, pixel)
        + 1.1 * fractalNoise(along.yzx + 1200.0 * bend, 1500.0, 3, pixel);
    // Gdzieniegdzie zamiast smug są baranki: altocumulusy w równych rzędach.
    float rows = 0.5 + 0.5 * sin(
        (q.x + q.y) / 1500.0 + 9.0 * bend + 2.0 * streaks);
    float flock = faded(cloudNoise(q / 3700.0).g, 0.6, 3700.0, pixel)
        * mix(0.75, 1.25, rows * clamp(2.0 - pixel / 60.0, 0.0, 1.0));
    float kind = faded(
        cloudNoise(TURNED * q / 140000.0).r, 0.5, 140000.0, pixel);
    streaks = mix(streaks, flock, smoothstep(0.95, 1.0, kind));
    float where = hasCloudMap(body)
        ? 0.25 + 0.75 * cloudMap(body, blown, pixel).b
        : body.radius > LARGE_BODY
        ? 0.5 + 1.2 * stormSystems(blown + 5e6, pixel)
        : cloudNoise(q.zyx / 160000.0).r;
    float patches = smoothstep(
        1.0 - body.cirrus, 1.6 - body.cirrus, where + 0.35 * bend);
    vec3 up = normalize(p);
    float latitude = dot(up, body.pole) + 0.08 * bend;
    float belt = smoothstep(
            body.cirrusSouth - 0.08, body.cirrusSouth + 0.08, latitude)
        * smoothstep(
            body.cirrusNorth + 0.08, body.cirrusNorth - 0.08, latitude);
    float thickness =
        belt * patches * smoothstep(0.30, 1.25, streaks) * 0.38;
    float sunHeight = dot(up, body.toStar);
    float through = exp(-thickness / max(abs(dot(ray, up)), 0.12));
    vec3 star = grayed(sunlight(body, altitude, sunHeight), 0.95) * SUN
        * eclipse(index, ray * hit, body.toStar);
    vec3 light = star * mediumGlow(thickness, dot(ray, body.toStar))
        + grayed(skyLight(body, sunHeight), 0.8);
    return vec4(light * (1.0 - through), through);
}
