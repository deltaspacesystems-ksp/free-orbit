// Prawdziwe niebo z narzedzia/niebo.py: spis gwiazd i obraz Drogi Mlecznej.
layout(set = 0, binding = 24) uniform sampler2DArray skyStars;
layout(set = 0, binding = 25) uniform sampler2D milkyWay;

const int STAR_CELLS = 512;         // jak StarMap.Cells
const int STAR_LAYERS = 3;          // jak StarMap.Layers
const float STAR_MARGIN = 0.25;     // reszta liczb jak w niebo.py
const float FAINTEST = 7.6;

// Jasność gwiazdy zerowej wielkości na środku jej kropki. Prawdziwa rozpiętość
// jest za duża dla ekranu, więc słabe gwiazdy są trochę podniesione.
const float STAR_LIGHT = 16.0;
const float STAR_CONTRAST = 0.74;
const float MILKY_LIGHT = 0.24;

// Przy grubszych pikselach (rad) światło gwiazdy rozkłada się na większą
// kropkę, więc ta jest ciemniejsza; inaczej niebo byłoby pełne plam.
const float FINE_PIXEL = 0.00125;

// Kierunek na kwadrat 0..1 rzutem ośmiościennym, jak w niebo.py.
vec2 octahedral(vec3 d) {
    vec2 p = d.xy / (abs(d.x) + abs(d.y) + abs(d.z));
    if (d.z < 0.0)
        p = (1.0 - abs(p.yx)) * mix(vec2(-1.0), vec2(1.0), step(0.0, p));
    return p * 0.5 + 0.5;
}

vec3 fromOctahedral(vec2 uv) {
    vec2 p = uv * 2.0 - 1.0;
    float z = 1.0 - abs(p.x) - abs(p.y);
    if (z < 0.0)
        p = (1.0 - abs(p.yx)) * mix(vec2(-1.0), vec2(1.0), step(0.0, p));
    return normalize(vec3(p, z));
}

// Od czerwonych olbrzymów (0) po błękitne gwiazdy (1).
vec3 starTint(float hue) {
    vec3 warm = vec3(1.0, 0.56, 0.28), cold = vec3(0.52, 0.70, 1.0);
    return hue < 0.5 ? mix(warm, vec3(1.0), hue * 2.0)
        : mix(vec3(1.0), cold, hue * 2.0 - 1.0);
}

// Niebo tła w kierunku ray.
vec3 stars(vec3 ray) {
    vec2 uv = octahedral(ray);
    vec3 root = textureLod(milkyWay, uv, 0.0).rgb;
    vec3 milky = root * root;
    // Mapa jest mocno pomarańczowa; oko i aparat widzą ją bledszą.
    milky = mix(vec3(dot(milky, vec3(0.3, 0.5, 0.2))), milky, 0.55);
    vec3 sum = milky * MILKY_LIGHT;
    ivec2 cell = ivec2(uv * float(STAR_CELLS));
    float spread = min(FINE_PIXEL / scene.pixelAngle, 1.0);
    for (int i = 0; i < STAR_LAYERS; i++) {
        vec4 star = texelFetch(skyStars, ivec3(cell, i), 0);
        if (star.z <= 0.0) break;
        vec2 place = vec2(cell)
            + star.xy * (1.0 + 2.0 * STAR_MARGIN) - STAR_MARGIN;
        vec3 off = fromOctahedral(place / float(STAR_CELLS)) - ray;
        float magnitude = FAINTEST - star.z * 10.0;
        float bright = pow(10.0, -0.4 * STAR_CONTRAST * magnitude);
        // Jasna gwiazda ma większą kropkę, jak na zdjęciu.
        float size = scene.pixelAngle * (0.75 + 0.5 * sqrt(bright));
        sum += starTint(star.w) * STAR_LIGHT * bright * spread
            * exp(-dot(off, off) / (size * size));
    }
    return sum;
}

// Tarcza gwiazdy układu z poświatą na tle behind.
vec3 shadeStar(Body star, vec3 ray, vec3 behind, inout float hit) {
    float toStar = star.radius + star.altitude;
    float disc = max(star.radius / toStar, scene.pixelAngle);
    float angle = length(ray + star.up);
    float cover = smoothstep(
        disc + scene.pixelAngle, disc - scene.pixelAngle, angle);
    if (cover > 0.5) hit = min(hit, toStar);
    float halo = 0.8 * exp(-angle / disc);
    return mix(behind, scene.starColor * 900.0, cover)
        + scene.starColor * halo;
}
