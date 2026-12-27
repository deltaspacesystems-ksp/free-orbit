// Prawdziwa powierzchnia z map: kolory, wysokości i nocne światła. Każda mapa
// to sześcian, który czyta się samym kierunkiem w układzie ciała.

layout(set = 0, binding = 10) uniform samplerCube colorMaps[MAX_MAPPED];
layout(set = 0, binding = 11) uniform samplerCube heightMaps[MAX_MAPPED];
layout(set = 0, binding = 12) uniform samplerCube lightMaps[MAX_MAPPED];

const int GROUND_STEPS = 72;
const int SHADOW_STEPS = 16;
const int GROUND_REFINES = 5;
// Tak stromy bywa grunt: w skali punktu mapy i na zboczach rzeźby.
const float STEEPEST = 0.15, STEEPEST_CARVED = 0.40;

// Ile metrów ma na gruncie punkt mapy o podanej krawędzi ściany.
float texelSize(Body body, int size) {
    return body.radius * PI * 0.5 / float(size);
}

float levelFor(Body body, int size, float pixel) {
    return max(log2(pixel / texelSize(body, size)), 0.0);
}

// Miejsce na ścianie sześcianu w skali -1..1 i numer ściany, według
// specyfikacji Vulkana.
vec3 onCube(vec3 q) {
    vec3 a = abs(q);
    if (a.x >= a.y && a.x >= a.z)
        return vec3(q.x > 0.0 ? -q.z : q.z, -q.y, q.x > 0.0 ? 0.0 : 1.0)
            / vec3(a.x, a.x, 1.0);
    if (a.y >= a.z)
        return vec3(q.x, q.y > 0.0 ? q.z : -q.z, q.y > 0.0 ? 2.0 : 3.0)
            / vec3(a.y, a.y, 1.0);
    return vec3(q.z > 0.0 ? q.x : -q.x, -q.y, q.z > 0.0 ? 4.0 : 5.0)
        / vec3(a.z, a.z, 1.0);
}

vec3 fromCube(vec2 st, float face) {
    if (face < 0.5) return vec3(1.0, -st.y, -st.x);
    if (face < 1.5) return vec3(-1.0, -st.y, st.x);
    if (face < 2.5) return vec3(st.x, 1.0, st.y);
    if (face < 3.5) return vec3(st.x, -1.0, -st.y);
    if (face < 4.5) return vec3(st.x, -st.y, 1.0);
    return vec3(-st.x, -st.y, -1.0);
}

// Wysokość z samej mapy, m; q to kierunek w układzie ciała, a pixel to rozmiar
// tego, co widać, m.
float mapHeight(Body body, vec3 q, float pixel) {
    if (body.map < 0 || body.groundRange <= 0.0) return 0.0;
    int size = textureSize(heightMaps[body.map], 0).x;
    float value;
    vec3 place = onCube(q);
    vec2 texel = (place.xy * 0.5 + 0.5) * float(size) - 0.5;
    vec2 corner = floor(texel);
    // Karta dzieli odstęp punktów tylko na 256 części, a z bliska to
    // kilkumetrowe schodki. Dlatego tam mieszamy sami.
    bool nearby = pixel * 500.0 < texelSize(body, size)
        && min(corner.x, corner.y) >= 0.0
        && max(corner.x, corner.y) < float(size) - 1.0;
    if (nearby) {
        vec2 middle = (corner + 1.0) / float(size) * 2.0 - 1.0;
        vec4 four = textureGather(
            heightMaps[body.map], fromCube(middle, place.z));
        vec2 part = texel - corner;
        value = mix(
            mix(four.w, four.z, part.x), mix(four.x, four.y, part.x), part.y);
    } else {
        value = textureLod(
            heightMaps[body.map], q, levelFor(body, size, pixel)).r;
    }
    return body.lowestGround + value * body.groundRange;
}

// Miejsce pod punktem podanym względem kamery: kierunek od środka ciała
// i to samo miejsce na kuli o jego promieniu, modulo DETAIL_PERIOD.
struct Spot { vec3 q; vec3 at; float altitude; };

Spot spotUnder(Body body, vec3 fromCamera) {
    // Z Ziemi różnica kwadratów odległości gubi kilometry wysokości.
    // Wektor od środka traci wtedy tylko kilkadziesiąt metrów.
    float altitude = body.altitude > 10.0 * body.radius
        ? length(body.up * (body.radius + body.altitude) + fromCamera)
            - body.radius
        : altitudeOf(body, fromCamera);
    float toCenter = body.radius + altitude;
    vec3 up = toBody(body, body.up);
    vec3 off = toBody(body, fromCamera);
    vec3 q = normalize(up * (body.radius + body.altitude) + off);
    // Bez odejmowania wielkich liczb, które gubi centymetry.
    vec3 at = body.anchor + body.radius / toCenter
        * (up * (body.altitude - altitude) + off);
    return Spot(q, at, altitude);
}

// Ile dzikiego terenu jest w tym miejscu, jak LaunchSite.WildnessAt.
float wildnessAt(Body body, vec3 q) {
    if (body.padClear <= 0.0) return 1.0;
    vec3 offset = q - body.padAt;
    float away = length(offset) * body.radius;
    float r = body.padClear;
    if (body.ground == LUNAR && away > r && away < 4.0 * r) {
        vec3 d = offset * (body.radius / away);
        float edge = d.x * d.y + d.z * (d.y - d.x);
        away = r + (away - r) * (1.0 + 0.45 * edge);
    }
    return smoothstep(body.padClear, 2.5 * body.padClear, away);
}

// Wysokość gruntu z mapy, z rzeźbą i z wyrównaniem przy platformie, m.
float groundHeight(Body body, Spot spot, float pixel) {
    bool carved = body.craters + body.hills > 0.0;
    float wild = carved ? wildnessAt(body, spot.q) : 1.0;
    if (wild <= 0.0) return body.padLevel;
    float ground = mapHeight(body, spot.q, pixel);
    if (!carved) return ground;
    ground += reliefAt(
        body, spot.q, spot.at, ground, pixel, 0, RAISED).height;
    return mix(body.padLevel, ground, wild);
}

// O ile punkt względem kamery jest nad gruntem, m.
float gapOver(Body body, vec3 fromCamera, float pixel) {
    Spot spot = spotUnder(body, fromCamera);
    return spot.altitude - groundHeight(body, spot, pixel);
}

float gapAbove(Body body, vec3 ray, float at, float pixelAngle) {
    return gapOver(body, ray * at, at * pixelAngle);
}

// Jaka część światła gwiazdy mija góry i wały kraterów między tym punktem
// a gwiazdą.
float terrainShadow(Body body, vec3 fromCamera, float pixel, float rise) {
    bool carved = body.craters + body.hills > 0.0;
    if (!carved || rise > 0.75 || pixel > 1500.0) return 1.0;
    float light = 1.0;
    float at = max(2.5 * pixel, 0.05);
    // Na równym placu żaden wał nie zasłania Słońca.
    if (body.ground == LUNAR && rise > 0.0)
        at = max(at, 0.99 * body.padClear - length(fromCamera - body.pad));
    float farthest = min((body.highestGround - body.lowestGround)
        / max(rise, 0.02), 60000.0);
    // Na łagodniejszych wałach podwajamy odstęp. Trzynaście próbek
    // daje zasięg 4096 kroków początkowych (poprzednio ok. 4422).
    bool lunar = body.ground == LUNAR;
    int steps = lunar ? 13 : SHADOW_STEPS;
    for (int i = 0; i < steps && at < farthest; i++) {
        vec3 p = fromCamera + body.toStar * at;
        float gap = gapOver(body, p, max(pixel, 0.03 * at));
        // Półcień: tarcza gwiazdy ma pół stopnia, a mapa bywa schodkowa.
        light = min(light, 0.5 + gap / (0.03 * at + 0.5 * pixel));
        if (light <= 0.0) return 0.0;
        at *= lunar ? 2.0 : 1.0 + max(0.45, 12.0 / float(SHADOW_STEPS));
    }
    return smoothstep(0.0, 1.0, light);
}

// Jak daleko jest planeta gazowa: 0 = widać jej chmury 3D, 1 = tylko mapę.
float gasFar(Body body) {
    return body.ground == GAS
        ? smoothstep(0.1, 0.3, body.altitude / body.radius) : 0.0;
}

// Odległość do gruntu wzdłuż promienia albo NEVER. pixelAngle to kąt
// widzenia piksela, bo dokładniej niż piksel trafiać nie trzeba.
float hitGround(Body body, vec3 ray, float pixelAngle) {
    float entry, leave;
    bool carved = body.craters + body.hills > 0.0;
    bool flatGround = !carved && (body.map < 0 || body.groundRange <= 0.0)
        || body.altitude * pixelAngle > body.highestGround;
    if (flatGround) {
        // Planeta gazowa kończy się głęboko pod chmurami.
        float level = body.ground == GAS
            ? body.lowestGround * (1.0 - gasFar(body)) : 0.0;
        bool hit = hitSphere(body, level, ray, entry, leave);
        return hit && entry > 0.0 ? entry : NEVER;
    }
    // Wewnątrz stożka wyrównanego placu wystarczy przecięcie z kulą.
    // Oba końce odcinka sprawdzamy z zapasem na wysokość nad mapą.
    if (body.ground == LUNAR && length(body.pad) < 0.99 * body.padClear
        && hitSphere(body, body.padLevel, ray, entry, leave)
        && entry > 0.0 && length(ray * entry - body.pad)
            < 0.99 * body.padClear)
        return entry;
    if (!hitSphere(body, body.highestGround, ray, entry, leave)
        || leave <= 0.0) return NEVER;
    float at = max(entry, 0.0);
    float end = leave;
    float lowest = body.lowestGround - 1.0
        - (carved ? 520.0 * (body.craters + body.hills) : 0.0);
    if (hitSphere(body, lowest, ray, entry, leave)
        && entry > 0.0) end = entry;

    float finest = carved ? 0.05 : 0.4
        * texelSize(body, textureSize(heightMaps[body.map], 0).x);
    float steepest = carved ? STEEPEST_CARVED : STEEPEST;
    if (body.ground == LUNAR) steepest = 0.27;
    float toCenter = body.radius + body.altitude;
    // Z daleka krok rzędu procenta odległości przeskoczyłby całą kulę.
    float fraction = carved ? 0.012 : pixelAngle;
    if (body.altitude > 10.0 * body.radius) fraction = max(pixelAngle, 1e-6);
    // Długi krok przecina odległe grzbiety, zostawiając dziury w tle.
    if (body.ground == LUNAR && body.altitude < body.radius)
        fraction = mix(0.005, fraction,
            smoothstep(0.32, 0.55, -dot(ray, body.up)));
    float before = at;
    float gapBefore = 0.0;
    for (int i = 0; i < GROUND_STEPS; i++) {
        float gap = gapAbove(body, ray, at, pixelAngle);
        if (gap <= 0.0) {
            if (i == 0) return max(at, 0.1);
            // Grunt przeciął promień na ostatnim kroku: szukaj miejsca,
            // gdzie prosta między końcami dochodzi do zera.
            for (int j = 0; j < GROUND_REFINES; j++) {
                // Poniżej ćwierci piksela interpolacja już wystarczy.
                if (body.ground == LUNAR && at - before < 0.25 * at
                    * pixelAngle) break;
                float part = gapBefore / (gapBefore - gap);
                float middle = mix(before, at, clamp(part, 0.02, 0.98));
                float found = gapAbove(body, ray, middle, pixelAngle);
                if (found > 0.0) {
                    before = middle;
                    gapBefore = found;
                } else {
                    at = middle;
                    gap = found;
                }
            }
            return mix(before, at, gapBefore / (gapBefore - gap));
        }
        if (at >= end) return NEVER;
        before = at;
        gapBefore = gap;
        float sinking =
            -(toCenter * dot(ray, body.up) + at) / body.radius;
        float safe = gap / max(sinking + steepest, 0.02);
        at = min(at + max(safe, max(
            finest, at * fraction)), end + 1.0);
    }
    return at;
}

// Nachylenie gruntu jako wektor normalny w układzie ciała.
vec3 groundNormal(Body body, vec3 q, float pixel) {
    if (body.groundRange <= 0.0) return q;
    float reach = max(
        texelSize(body, textureSize(heightMaps[body.map], 0).x), pixel);
    if (body.ground == LUNAR) reach = max(0.55 * reach, pixel);
    vec3 aside = normalize(cross(q, abs(q.z) < 0.9
        ? vec3(0.0, 0.0, 1.0) : vec3(1.0, 0.0, 0.0)));
    vec3 across = cross(q, aside);
    float step = reach / body.radius;
    #define HEIGHT(off) mapHeight(body, normalize(q + (off) * step), reach)
    vec2 slope = vec2(
        HEIGHT(aside) - HEIGHT(-aside),
        HEIGHT(across) - HEIGHT(-across)) / (2.0 * reach);
    return normalize(q - aside * slope.x - across * slope.y);
}
