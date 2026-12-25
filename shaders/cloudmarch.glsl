const float LONGEST_MARCH = 110000.0;       // m
const float SHORTEST_STEP = 28.0;           // m
const float USUAL_STEPS = 72.0;             // jak CloudSteps w Game.cs
const float EMPTY_STEP = 4.0;               // krok w czystym powietrzu
const float SAME_WEATHER = 450.0;           // m, tyle pogoda się nie zmienia
const int LIGHT_STEPS = 5;
const float SKY_TAP = 160.0;                // m, próbka ku niebu

layout(set = 0, binding = 9) uniform sampler2D cloudShadows;

// Ile światła gwiazdy dociera przez chmury do punktu p względem środka
// ciała. Mapa cieni jest tylko dla najbliższego ciała.
float cloudShadow(int index, vec3 p, float altitude, float sunHeight) {
    Body body = scene.bodies[index];
    if (index < scene.bodyCount - 1
        || body.cloudExtinction <= 0.0
        || sunHeight <= -0.05
        || altitude >= body.cloudTop
    ) return 1.0;
    vec2 place = (p - body.up * body.radius) * shadowAxes(body.toStar);
    vec2 onMap = place / (abs(place) + shadowScale(body));
    float light = textureLod(
        cloudShadows, vec2(onMap.x, -onMap.y) * 0.5 + 0.5, 0.0).r;
    // Im wyżej w warstwie, tym mniej chmur nad punktem.
    float above = smoothstep(body.cloudBottom, body.cloudTop, altitude);
    return mix(light, 1.0, above);
}

// Rozmiar piksela chmur w odległości at, m. Chmury mają niższą
// rozdzielczość niż reszta sceny.
float cloudPixel(float at) {
    return at * scene.pixelAngle * pass.sceneUsed.y / pass.volumeUsed.y;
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

// Gęstość na drodze światła od gwiazdy do punktu p, razy metry. Pierwsza
// próbka ze szczegółami, żeby kłęby rzucały na siebie cienie. shift rozmywa
// granice między próbkami, inaczej widać je na chmurze jako warstwy.
float cloudAlongLight(
    Body body, vec3 p, Weather weather, float pixel, float shift
) {
    float sum = 0.0;
    float reach = 40.0 * (0.6 + 0.9 * shift);
    for (int i = 0; i < LIGHT_STEPS; i++) {
        bool detailed = i < 2 && pixel < 60.0;
        vec3 probe = p + body.toStar * reach;
        sum += cloudDensity(body, probe, weather, pixel, detailed) * reach;
        reach *= 2.3;
    }
    return sum;
}

// Długość kroku: drobna blisko kamery, a z orbity podzielona po równo.
// Im większy piksel (m), tym mniej kroków wystarcza.
float cloudStep(float at, float span, int i) {
    float parts = mix(18.0, 9.0, smoothstep(20.0, 90.0, cloudPixel(at)));
    float finer = USUAL_STEPS / float(scene.cloudSteps);
    float shortest = SHORTEST_STEP * finer;
    float wanted = clamp(
        at * 0.011 * finer, shortest, max(span / parts * finer, shortest));
    // Pod koniec budżetu kroki rosną, żeby dojść do horyzontu.
    return wanted * (1.0 + 4.0 * pow(float(i) / scene.cloudSteps, 3.0));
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
    float at = from + shift * cloudStep(from, to - from, 0) * EMPTY_STEP;
    bool inside = false;
    int missed = 0;
    float weatherUntil = -1.0;
    Weather weather;
    for (int i = 0; i < scene.cloudSteps && at < to; i++) {
        float stride = cloudStep(at, to - from, i);
        float pixel = cloudPixel(at);
        vec3 p = center + ray * at;
        if (at > weatherUntil) {
            weather = weatherAt(body, upwind(body, p), pixel);
            weatherUntil = at + SAME_WEATHER * (0.4 + shift);
        }
        float density = cloudDensity(body, p, weather, pixel, inside);
        float crease = cloudCrease;
        if (!inside) {
            // Brzeg chmury leży gdzieś w ostatnim długim kroku: cofnij się
            // i przejdź go jeszcze raz, drobno.
            inside = density > 0.0;
            at += (inside ? 1.0 - EMPTY_STEP : EMPTY_STEP) * stride;
            at = max(at, from + shift * stride);
            missed = 0;
            continue;
        }
        if (density <= 0.0) {
            at += stride;
            inside = ++missed < 5;
            continue;
        }
        missed = 0;

        float level = clamp(cloudLevel(body, p), 0.0, 1.0);
        float sunHeight = dot(normalize(p), body.toStar);
        float altitude = mix(body.cloudBottom, body.cloudTop, level);
        vec3 star =
            whitened(sunlight(body, altitude, sunHeight)) * shade * SUN;
        float depth = body.cloudExtinction
            * cloudAlongLight(body, p, weather, pixel, shift);
        // Niebo świeci z góry i zagląda do szczelin tym słabiej, im głębiej.
        // Chmura miesza jego barwy, więc jej cienie są szare.
        float above = cloudDensity(
            body, p + normalize(p) * SKY_TAP, weather, pixel, false);
        vec3 sky = whitened(skyLight(body, sunHeight))
            * skyThrough(above * body.cloudExtinction * SKY_TAP)
            * mix(2.2, 0.8, crease);
        // Grunt odbija część światła z powrotem na podstawę.
        vec3 bounced = star * 0.04 * max(sunHeight, 0.0) * (1.0 - level)
            * mix(1.4, 0.7, crease);
        vec3 light = star * mediumGlow(depth, turn) + sky + bounced
            + flashLight(ray * at);

        float passing = exp(-density * body.cloudExtinction * stride);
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
    float pixel = cloudPixel(hit);
    float bend = faded(cloudNoise(q / 90000.0).r, 0.5, 90000.0, pixel);
    float streaks = 0.6 * faded(
            cloudNoise(q / 21000.0 + bend * 0.35).g, 0.6, 21000.0, pixel)
        + 0.4 * faded(
            cloudNoise(q.yxz / 5200.0 + bend).g, 0.6, 5200.0, pixel);
    // Gdzieniegdzie zamiast smug są baranki: altocumulusy w równych rzędach.
    float rows = 0.5 + 0.5 * sin(
        (q.x + q.y) / 1500.0 + 9.0 * bend + 2.0 * streaks);
    float flock = faded(cloudNoise(q / 6100.0).g, 0.6, 6100.0, pixel)
        * mix(0.75, 1.25, rows * clamp(2.0 - pixel / 60.0, 0.0, 1.0));
    float kind = faded(
        cloudNoise(TURNED * q / 140000.0).r, 0.5, 140000.0, pixel);
    streaks = mix(streaks, flock, smoothstep(0.45, 0.6, kind));
    float where = body.radius > LARGE_BODY
        ? 0.5 + 1.2 * stormSystems(blown + 5e6, pixel)
        : cloudNoise(q.zyx / 160000.0).r;
    float patches = smoothstep(
        1.0 - body.cirrus, 1.6 - body.cirrus, where + 0.35 * bend);
    float thickness = patches * smoothstep(0.25, 0.85, streaks) * 0.55;

    vec3 up = normalize(p);
    float sunHeight = dot(up, body.toStar);
    float through = exp(-thickness / max(abs(dot(ray, up)), 0.12));
    vec3 star = sunlight(body, altitude, sunHeight) * SUN
        * eclipse(index, ray * hit, body.toStar);
    vec3 light = star * mediumGlow(thickness, dot(ray, body.toStar))
        + skyLight(body, sunHeight);
    return vec4(light * (1.0 - through), through);
}
