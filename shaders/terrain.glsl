// Prawdziwa powierzchnia z map: kolory, wysokości i nocne światła. Każda mapa
// to sześcian, który czyta się samym kierunkiem w układzie ciała.

const int MAX_MAPPED = 4;       // jak Content.MaxMapped
layout(set = 0, binding = 10) uniform samplerCube colorMaps[MAX_MAPPED];
layout(set = 0, binding = 11) uniform samplerCube heightMaps[MAX_MAPPED];
layout(set = 0, binding = 12) uniform samplerCube lightMaps[MAX_MAPPED];

const int GROUND_STEPS = 40;
const int GROUND_REFINES = 5;
const float STEEPEST = 0.15;    // tak stromy bywa grunt w skali punktu mapy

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

// Wysokość gruntu, m; q to kierunek w układzie ciała, a pixel to rozmiar
// tego, co widać, m.
float groundHeight(Body body, vec3 q, float pixel) {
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

// O ile promień jest nad gruntem w odległości at, m.
float gapAbove(Body body, vec3 ray, float at, float pixelAngle) {
    vec3 p = body.up * (body.radius + body.altitude) + ray * at;
    return altitudeAt(body, ray, at)
        - groundHeight(body, toBody(body, p), at * pixelAngle);
}

// Odległość do gruntu wzdłuż promienia albo NEVER. pixelAngle to kąt
// widzenia piksela, bo dokładniej niż piksel trafiać nie trzeba.
float hitGround(Body body, vec3 ray, float pixelAngle) {
    float entry, leave;
    bool flatGround = body.map < 0 || body.groundRange <= 0.0
        || body.altitude * pixelAngle > body.highestGround;
    if (flatGround) {
        bool hit = hitSphere(body, 0.0, ray, entry, leave);
        return hit && entry > 0.0 ? entry : NEVER;
    }
    if (!hitSphere(body, body.highestGround, ray, entry, leave)
        || leave <= 0.0) return NEVER;
    float at = max(entry, 0.0);
    float end = leave;
    if (hitSphere(body, body.lowestGround - 1.0, ray, entry, leave)
        && entry > 0.0) end = entry;

    float finest = 0.4
        * texelSize(body, textureSize(heightMaps[body.map], 0).x);
    float toCenter = body.radius + body.altitude;
    float before = at;
    float gapBefore = 0.0;
    for (int i = 0; i < GROUND_STEPS; i++) {
        float gap = gapAbove(body, ray, at, pixelAngle);
        if (gap <= 0.0) {
            if (i == 0) return max(at, 0.1);
            // Grunt przeciął promień na ostatnim kroku: szukaj miejsca,
            // gdzie prosta między końcami dochodzi do zera.
            for (int j = 0; j < GROUND_REFINES; j++) {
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
        float safe = gap / max(sinking + STEEPEST, 0.02);
        at = min(at + max(safe, max(finest, at * pixelAngle)), end + 1.0);
    }
    return at;
}

// Nachylenie gruntu jako wektor normalny w układzie ciała.
vec3 groundNormal(Body body, vec3 q, float pixel) {
    if (body.groundRange <= 0.0) return q;
    float reach = max(
        texelSize(body, textureSize(heightMaps[body.map], 0).x), pixel);
    vec3 aside = normalize(cross(q, abs(q.z) < 0.9
        ? vec3(0.0, 0.0, 1.0) : vec3(1.0, 0.0, 0.0)));
    vec3 across = cross(q, aside);
    float step = reach / body.radius;
    #define HEIGHT(off) groundHeight(body, normalize(q + (off) * step), reach)
    vec2 slope = vec2(
        HEIGHT(aside) - HEIGHT(-aside),
        HEIGHT(across) - HEIGHT(-across)) / (2.0 * reach);
    return normalize(q - aside * slope.x - across * slope.y);
}
