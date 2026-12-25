const float PAD_HALF = 34.0;        // m, połowa boku płyty startowej
const float ROAD_HALF = 5.0;        // m, połowa szerokości drogi
const float ROAD_LENGTH = 1400.0;   // m, od płyty na południe

// Punkt gruntu widziany w tym pikselu.
struct Ground {
    vec3 fromCamera;    // m
    vec3 up;            // od środka ciała
    vec3 normal;        // z nachyleniem terenu
    vec3 local;         // miejsce w układzie ciała, m
    vec3 detail;        // to samo, ale dokładnie i modulo DETAIL_PERIOD
    float altitude;     // m
    float pixel;        // rozmiar piksela na gruncie, m
};

// Szum gruntu powtarza się co 8 najdłuższych fal, czyli czasem co kilkaset
// metrów. Po takim zagięciu miejsca sąsiednie powtórzenia nie pasują do
// siebie, a całość wciąż wraca po DETAIL_PERIOD.
vec3 unrepeated(vec3 place) {
    const float turn = 2.0 * PI / DETAIL_PERIOD;
    return place
        + 130.0 * sin(place.yzx * turn * 7.0)
        + 45.0 * sin(place.zxy * turn * 19.0);
}

// Miejsce względem środka platformy startowej: na wschód i na północ, m.
vec2 fromPad(Body body, Ground ground) {
    vec3 off = ground.fromCamera - body.pad;
    vec3 east = normalize(cross(body.pole, ground.up));
    bool hasPad = body.kind == WITH_LAUNCH_PAD && dot(off, off) < 1e12;
    return hasPad
        ? vec2(dot(off, east), dot(off, cross(ground.up, east)))
        : vec2(1e6);
}

// Płyta startowa i droga do niej: kolor i krycie (a). place jak z fromPad.
vec4 padColor(vec2 place, float detail, float pixel) {
    vec2 q = abs(place);
    float slab = max(q.x, q.y) - PAD_HALF;
    float road = max(
        q.x - ROAD_HALF, abs(place.y + 0.5 * ROAD_LENGTH)
            - 0.5 * ROAD_LENGTH);
    float edge = min(slab, road) / max(pixel, 0.02);
    if (edge > 1.0) return vec4(0.0);

    vec3 concrete = vec3(0.23, 0.22, 0.20) * (1.0 + 1.1 * detail);
    // Dylatacje co 8,5 m.
    vec2 tile = abs(mod(place, 8.5) - 4.25);
    float joints = drawnLine(4.25 - max(tile.x, tile.y), 0.06, pixel);
    concrete *= 1.0 - 0.5 * joints;
    // Osmalenie po dawnych startach, rozwiane na boki.
    float around = length(place) * (1.0 + 1.6 * detail);
    concrete = mix(
        vec3(0.028, 0.026, 0.024), concrete,
        smoothstep(3.0, 30.0, around));
    // Stalowy stół z otworem na płomień.
    float hole = max(q.x, q.y) - ship.hullRadius * 1.15;
    float table = hole - 1.6;
    concrete = mix(
        concrete, vec3(0.09, 0.085, 0.08),
        clamp(0.5 - table / pixel, 0.0, 1.0));
    concrete = mix(
        concrete, vec3(0.006), clamp(0.5 - hole / pixel, 0.0, 1.0));

    vec3 asphalt = vec3(0.055, 0.053, 0.05) * (1.0 + 1.2 * detail);
    return vec4(
        slab < 0.0 ? concrete : asphalt, clamp(0.5 - edge, 0.0, 1.0));
}

// Kolor gruntu (rgb) i ile w nim lądu (a, 0 = woda), z prawdziwej mapy.
vec4 mappedColor(Body body, Ground ground, float detail, float toPad) {
    float texel =
        texelSize(body, textureSize(colorMaps[body.map], 0).x);
    // Mapa jest zbyt gruba, żeby oglądać ją z bliska, więc brzegi plam
    // układają się wzdłuż szumu, jak prawdziwe brzegi.
    float close = 1.0 - smoothstep(0.5, 2.0, ground.pixel / texel);
    vec3 q = ground.local;
    if (close > 0.0) {
        vec3 far = ground.detail;
        vec3 bent = vec3(
            fractalNoise(far, 3000.0, 6, ground.pixel),
            fractalNoise(far.yzx + 911.0, 3000.0, 6, ground.pixel),
            fractalNoise(far.zxy + 377.0, 3000.0, 6, ground.pixel));
        q += bent * texel * 1.1 * close;
    }
    vec3 color = textureLod(
        colorMaps[body.map], q,
        max(log2(ground.pixel / texel), 0.0)).rgb;
    if (body.atmosphereTop <= 0.0) return vec4(color, 1.0);

    float blue = (color.b - color.r) / max(color.b + color.r, 1e-3);
    float bright = dot(color, vec3(0.333));
    float land = 1.0 - smoothstep(0.28, 0.42, blue)
        * (1.0 - smoothstep(0.12, 0.25, bright));

    // Mapa nie zna przylądków węższych niż kilometr, a kosmodromy stoją na
    // takich, więc wokół platformy ląd jest zawsze.
    float cape = 1.0 - smoothstep(-200.0, 200.0, toPad - 6e3 - 9e3 * detail);
    // Zarośla na piasku.
    vec3 scrub = mix(
        vec3(0.030, 0.042, 0.016), vec3(0.125, 0.115, 0.066),
        smoothstep(-0.02, 0.30, detail));
    return vec4(mix(color, scrub, cape * (1.0 - land)), max(land, cape));
}

// To samo dla wymyślonego ciała: kontynenty z szumu.
vec4 inventedColor(Body body, Ground ground, float detail, float toPad) {
    vec3 p = ground.local;
    vec3 seed = vec3(body.seed * 1.37e6);
    // Pod platformą zawsze jest ląd.
    float land = body.landBias
        + fractalNoise(p + seed, body.radius * 0.44, 9, ground.pixel)
        + 0.3 * exp(-toPad * toPad / 2.5e9);
    float region =
        fractalNoise(p + seed, body.radius * 0.11, 5, ground.pixel);
    vec3 soil = mix(
        body.lowland, body.highland,
        smoothstep(-0.12, 0.16, region + detail * 0.3));
    float iceEdge = abs(p.z) / body.radius - body.iceFrom
        + region * 0.15 + detail * 0.05;
    soil = mix(soil, body.ice, smoothstep(-0.03, 0.03, iceEdge));

    vec3 water = mix(
        body.shallowWater, body.deepWater, smoothstep(0.0, -0.05, land));
    float isLand = smoothstep(-0.003, 0.003, land);
    return vec4(mix(water, soil, isLand), isLand);
}

// Nachylenie od kraterów o średnicy do size metrów; place modulo
// DETAIL_PERIOD, a odpowiedź w układzie ciała.
vec3 craterSlope(vec3 place, float size, float pixel) {
    float seen = clamp(size / pixel * 0.12 - 1.0, 0.0, 1.0);
    if (seen <= 0.0) return vec3(0.0);
    float cells = DETAIL_PERIOD / size;
    vec3 p = place / size;
    vec3 corner = floor(p - 0.5);
    vec3 slope = vec3(0.0);
    for (int i = 0; i < 8; i++) {
        vec3 cell = corner + vec3(i & 1, (i >> 1) & 1, i >> 2);
        ivec3 id = ivec3(mod(cell, cells));
        float age = hash(id);
        vec3 center = cell + 0.3 + 0.4 * vec3(
            hash(id + 1009), hash(id + 2017), hash(id + 3023));
        vec3 off = p - center;
        float radius = 0.16 + 0.26 * hash(id + 4021);
        float d = length(off) / radius;
        // Misa opadająca do środka, a za krawędzią łagodny wał.
        float tilt = d < 1.0 ? d * d : -1.4 * max(1.4 - d, 0.0);
        slope += off / (radius * max(d, 0.01)) * tilt * 0.55 * age * age;
    }
    return slope * seen;
}

// Łagodne pagórki o długości do 750 m.
vec3 hillSlope(vec3 place, float pixel) {
    float reach = max(pixel, 3.0);
    #define HILL(off) fractalNoise(place + (off) * reach, 750.0, 6, pixel)
    float here = HILL(vec3(0.0));
    return 45.0 / reach * vec3(
        HILL(vec3(1.0, 0.0, 0.0)) - here,
        HILL(vec3(0.0, 1.0, 0.0)) - here,
        HILL(vec3(0.0, 0.0, 1.0)) - here);
}

// Szczegóły drobniejsze niż mapa wysokości: na skałach bez powietrza
// kratery, a na lądach (land = 1) pagórki.
vec3 roughNormal(Body body, Ground ground, float land) {
    if (ground.pixel > 180.0 || land <= 0.0) return ground.normal;
    vec3 slope = vec3(0.0);
    if (body.atmosphereTop > 0.0)
        slope = land * hillSlope(unrepeated(ground.detail), ground.pixel);
    else
        for (float size = 1500.0; size > 5.0; size *= 0.25)
            slope += craterSlope(ground.detail, size, ground.pixel);
    slope = fromBody(body, slope);
    return normalize(
        ground.normal - slope + ground.up * dot(slope, ground.up));
}

// Jak gęste są zarośla, 0..1; place modulo DETAIL_PERIOD.
float thicketAt(vec3 place, float pixel) {
    place = unrepeated(place);
    float bushes = fractalNoise(place.zxy + 53.0, 60.0, 6, pixel);
    float groves = fractalNoise(place.yzx + 177.0, 600.0, 3, pixel);
    return smoothstep(-0.02, 0.10, bushes + 0.9 * groves);
}

// Ile światła zostawiają gruntowi zarośla. Z daleka zlewają się w średnią,
// więc kolor z mapy się nie zmienia.
float thickets(Ground ground, float land) {
    if (land <= 0.0 || ground.pixel > 60.0) return 1.0;
    float covered = thicketAt(ground.detail, ground.pixel);
    float seen = 1.0 - smoothstep(12.0, 60.0, ground.pixel);
    return mix(1.0, mix(1.32, 0.55, covered), seen * land);
}

vec4 groundColor(Body body, Ground ground, vec2 place) {
    float detail = fractalNoise(ground.detail, 3000.0, 9, ground.pixel);
    float toPad = length(place);
    vec4 color = body.map >= 0
        ? mappedColor(body, ground, detail, toPad)
        : inventedColor(body, ground, detail, toPad);
    color.rgb *= 1.0 + 2.0 * detail * color.a;
    if (body.atmosphereTop > 0.0 && body.map >= 0)
        color.rgb *= thickets(ground, color.a);
    vec4 pad = padColor(place, detail, ground.pixel);
    return vec4(mix(color.rgb, pad.rgb, pad.a), max(color.a, pad.a));
}

Ground groundAt(Body body, vec3 ray, float at) {
    Ground ground;
    vec3 p = body.up * (body.radius + body.altitude) + ray * at;
    ground.fromCamera = ray * at;
    ground.up = normalize(p);
    ground.local = toBody(body, p);
    ground.detail = body.anchor + toBody(body, ground.fromCamera);
    float grazing = max(-dot(ray, ground.up), 0.03);
    // Pod małym kątem piksel jest długi, ale wciąż wąski: średnia obu.
    ground.pixel = max(at * scene.pixelAngle / sqrt(grazing), 0.01);
    ground.normal = ground.up;
    ground.altitude = 0.0;
    if (body.map >= 0 && body.groundRange > 0.0) {
        vec3 q = normalize(ground.local);
        ground.normal =
            fromBody(body, groundNormal(body, q, ground.pixel));
        ground.altitude = max(groundHeight(body, q, ground.pixel), 0.0);
    }
    return ground;
}

// Światło od gruntu odległego o at wzdłuż promienia.
