// Deszcz: zasłona pod chmurą widoczna z daleka i krople tuż przy kamerze.

const int RAIN_STEPS = 10;
const float RAIN_REACH = 45000.0;       // m
const float RAIN_THICK = 4.5e-4;        // 1/m w ulewie, widać na 2 km
const float RAIN_FALLS = 9.0;           // m/s

// Zasłona deszczu między podstawą chmur a gruntem.
Medium marchRain(
    int index, vec3 center, vec3 ray, float limit, float split, float shift
) {
    Body body = scene.bodies[index];
    float entry, leave;
    if (body.cloudExtinction <= 0.0
        || !hitSphere(body, body.cloudBottom + 200.0, ray, entry, leave)
        || leave <= 0.0) return EMPTY;
    float from = max(entry, 0.0);
    float to = min(min(leave, limit), from + RAIN_REACH);
    // Z orbity zasłony są cieńsze niż piksel.
    if (to <= from || cloudPixel(from) > 300.0) return EMPTY;

    float shade = eclipse(index, ray * from, body.toStar);
    Medium medium = startMarch();
    float before = 0.0;
    for (int i = 0; i < RAIN_STEPS; i++) {
        float part = float(i + 1) / float(RAIN_STEPS);
        float end = part * part;
        float at = mix(from, to, mix(before, end, shift));
        float stride = (end - before) * (to - from);
        before = end;
        vec3 p = center + ray * at;
        vec3 q = upwind(body, p);
        float rain = weatherAt(body, q, cloudPixel(at)).rain;
        if (rain <= 0.0) continue;

        // Smugi: wzór prawie stały w pionie.
        float altitude = length(p) - body.radius;
        vec3 column = q * (1.0 - 0.9 * altitude / length(q));
        float shafts = smoothstep(
            0.25, 0.75, cloudNoise(column / 5200.0).r);
        float amount = RAIN_THICK * rain * (0.35 + 0.9 * shafts);
        float sunHeight = dot(normalize(p), body.toStar);
        vec3 star = SUN * shade * sunlight(body, altitude, sunHeight)
            * cloudShadow(index, p, altitude, sunHeight);
        vec3 light = star * henyey(0.5, dot(ray, body.toStar))
            + skyLight(body, sunHeight) * 0.8
            + 0.25 * flashLight(ray * at);
        add(medium, light, exp(-amount * stride), at, split);
    }
    return endMarch(medium);
}

// Krople przy kamerze: trzy walce kresek wokół niej. Zwraca krycie.
float rainStreaks(vec3 ray) {
    if (storm.x <= 0.0) return 0.0;
    Body body = scene.bodies[scene.bodyCount - 1];
    vec3 east = normalize(cross(body.pole, body.up));
    float level = dot(ray, body.up);
    vec2 aside = vec2(dot(ray, east), dot(ray, cross(body.up, east)));
    float turn = atan(aside.y, aside.x) / (2.0 * PI) + 0.5;
    float slope = level / max(length(aside), 1e-3);
    float shown = 0.0;
    for (int i = 0; i < 3; i++) {
        float distance = 4.0 * pow(2.3, float(i));
        float columns = 230.0 * pow(1.9, float(i));
        float u = turn * columns;
        ivec3 seed = ivec3(int(floor(u)), i, 211);
        float drop = 1.3 + 0.9 * float(i);      // m między kreskami
        float v = (slope * distance + scene.clock * RAIN_FALLS) / drop
            + 31.0 * hash(seed);
        float pick = hash(seed + ivec3(0, 0, int(floor(v)) + 1));
        float off = abs(fract(u) - 0.3 - 0.4 * hash(seed + 7));
        // Szerokość kreski w kolumnie: kropla ma milimetry, ale nie może
        // być cieńsza niż piksel.
        float width = scene.pixelAngle * columns / (2.0 * PI) * 0.6;
        float streak = smoothstep(width * 1.6, width * 0.4, off)
            * smoothstep(0.0, 0.1, fract(v))
            * smoothstep(0.45, 0.25, fract(v));
        shown += streak * step(pick, 0.75 * storm.x);
    }
    // Patrząc prosto w górę albo w dół, walce zbiegają się w punkt.
    return 0.13 * shown * smoothstep(3.5, 1.5, abs(slope));
}
