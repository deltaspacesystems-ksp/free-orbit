// Rzeźba gruntu drobniejsza niż mapa wysokości, w czterech skalach. Te same
// wzory liczy Relief.cs dla fizyki, więc zmieniać razem.

layout(set = 0, binding = 23) uniform sampler2DArray reliefMaps;

const int CRATERS = 0;
const int HILLS = 1;
const float RELIEF_SIZE = 1024.0;       // punkty na bok kwadratu
const float RELIEF_RANGE = 0.05;        // pełny zakres w bokach kwadratu
const float FULL_HILLS = 1200.0;        // m

// Pierwsze cztery kwadraty podnoszą grunt, jak w Relief.cs. Dwa ostatnie są
// za drobne, żeby na nich stać, więc tylko cieniują.
const int RAISED = 4;
const int CARVED_ALL = 6;
const float RELIEF_TILES[6] =
    float[](8000.0, 1500.0, 240.0, 30.0, 6.0, 1.25);
const float CRATER_SHARE[6] = float[](0.8, 0.8, 0.7, 0.5, 0.42, 0.30);
const float HILL_SHARE[6] = float[](1.0, 0.0, 0.4, 0.4, 0.46, 0.42);

// Wysokość (x, m), nachylenia (yz) i jasność (w).
struct Carved { float height; vec3 slope; float bright; };

float reliefWave(float x) {
    float f = fract(x) - 0.5;
    return 5.196 * f * (1.0 - 4.0 * f * f);
}

float reliefPatches(vec2 uv) {
    float blend = 0.5
        + reliefWave((uv.x + 0.31 * uv.y) / DETAIL_PERIOD * 5.0 + 0.2)
        + reliefWave((uv.y - 0.27 * uv.x) / DETAIL_PERIOD * 4.0 + 0.7);
    vec2 edge = clamp(
        min(uv, DETAIL_PERIOD - uv) / 1500.0, vec2(0.0), vec2(1.0));
    return smoothstep(0.4, 0.6, blend * edge.x * edge.y);
}

vec4 reliefTexel(int layer, vec2 st, float lod) {
    return textureLod(reliefMaps, vec3(st, float(layer)), lod) * 2.0 - 1.0;
}

// Jeden kwadrat; uv zostaje w swoich osiach także po zamianie współrzędnych.
vec4 reliefTile(int layer, int i, vec2 uv, float patches, float lod) {
    bool turned = i % 2 == 1;
    vec2 st = (turned ? uv.yx : uv) / RELIEF_TILES[i]
        + vec2(0.37, 0.61) * float(i);
    vec4 first = reliefTexel(layer, st, lod);
    if (turned) first.yz = first.zy;
    if (i > 0 || patches <= 0.0) return first;
    vec4 second = reliefTexel(layer, st.yx + vec2(0.43, 0.19), lod);
    return mix(first, second.xzyw, patches);
}

// W pasie z każdej strony brzegu są te same dwie próbki.
// Przesunięcie pochodzi z numeru pasa na kuli, nie z lokalnego UV.
vec4 inBand(vec2 st, float band, float lod) {
    uint n = uint(int(band)) * 1597334673u;
    n = (n ^ (n >> 15)) * 2246822519u;
    vec2 shift = vec2(n & 65535u, n >> 16) / 65536.0;
    bool turn = (n & 1u) != 0u;
    vec2 uv = (turn ? st.yx : st) + shift;
    vec4 sampleAt = reliefTexel(CRATERS, uv, lod);
    return 0.48 * (turn ? sampleAt.xzyw : sampleAt);
}

vec4 lunarTile(vec2 uv, vec2 region, float lod, int i) {
    bool turn = i % 2 == 1;
    vec2 st = (turn ? uv.yx : uv) / RELIEF_TILES[i]
        + vec2(0.37, 0.61) * float(i);
    if (i > 0) {
        const float waves[6] = float[](0, 5, 29, 233, 1167, 5599);
        vec2 p = st * (waves[i] * RELIEF_TILES[i] / DETAIL_PERIOD);
        float x = reliefWave(p.x), y = reliefWave(p.y);
        vec2 shifted = st + 0.09 * vec2(y, -x);
        vec4 part = reliefTexel(CRATERS, shifted, lod);
        float depth = i < RAISED ? 0.44 + 0.13 * (x - y) : 1.0;
        return depth * (turn ? part.xzyw : part);
    }
    float at = region.x + 0.683 * region.y
        + 0.21 * reliefWave(region.y * 0.37);
    float band = floor(at);
    float blend = smoothstep(0.31, 0.69, fract(at));
    vec4 first = inBand(st, band, lod);
    if (blend <= 0.0) return first;
    return mix(first, inBand(st, band + 1.0, lod), blend);
}

vec4 reliefPlane(
    vec2 uv, vec2 region, bool lunar, float craters, float hills, float pixel,
    int from, int to
) {
    float patches = reliefPatches(uv);
    vec4 sum = vec4(0.0);
    for (int i = from; i < to; i++) {
        float tile = RELIEF_TILES[i];
        // Dalej z całego kwadratu zostaje jeden punkt o średniej wysokości.
        if (pixel > tile * 0.06) break;
        float lod = max(log2(pixel * RELIEF_SIZE / tile), 0.0);
        vec4 part = vec4(0.0);
        if (craters > 0.0)
            part += craters * CRATER_SHARE[i]
                * (lunar
                    ? lunarTile(uv, region, lod, i)
                    : reliefTile(CRATERS, i, uv, patches, lod));
        if (hills > 0.0 && HILL_SHARE[i] > 0.0)
            part += hills * HILL_SHARE[i]
                * reliefTile(HILLS, i, uv, patches, lod);
        // Na placu zachowaj z odległości ślad zasypanych zagłębień.
        if (lunar && from == 2 && i == 2)
            part *= 0.68 * smoothstep(0.06, 0.45, pixel);
        sum += part * vec4(tile * RELIEF_RANGE, 1.0, 1.0, 1.0);
    }
    return sum;
}

float craterShare(Body body) { return body.craters; }

float hillShare(Body body, float ground) {
    return body.hills * (body.ground == LIVING
        ? clamp(ground / FULL_HILLS, 0.0, 1.0) : 1.0);
}

// spot to miejsce na kuli o promieniu ciała, modulo DETAIL_PERIOD, a ground
// wysokość z mapy. Liczą się kwadraty od from do to - 1.
Carved reliefAt(
    Body body, vec3 q, vec3 spot, float ground, float pixel, int from, int to
) {
    Carved carved = Carved(0.0, vec3(0.0), 0.0);
    float craters = craterShare(body);
    float hills = hillShare(body, ground);
    if (craters + hills <= 0.0 || pixel > RELIEF_TILES[0] * 0.06)
        return carved;
    vec3 weight = q * q;
    weight *= weight;
    weight = max(weight * weight - 0.008, vec3(0.0));
    weight /= weight.x + weight.y + weight.z;
    vec3 region = q * (body.radius / 4070.0);
    spot = mod(spot, DETAIL_PERIOD);
    vec4 sum = vec4(0.0);
    for (int axis = 0; axis < 3; axis++) {
        if (weight[axis] <= 0.0) continue;
        int next = (axis + 1) % 3, last = (axis + 2) % 3;
        vec4 plane = reliefPlane(
            vec2(spot[next], spot[last]), vec2(region[next], region[last]),
            body.ground == LUNAR, craters, hills, pixel, from, to);
        carved.height += weight[axis] * plane.x;
        carved.slope[next] += weight[axis] * plane.y;
        carved.slope[last] += weight[axis] * plane.z;
        carved.bright += weight[axis] * plane.w;
    }
    return carved;
}
