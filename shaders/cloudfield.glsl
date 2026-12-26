// Kształty chmur wyhodowane w symulacji powietrza, z narzedzia/cumulus.py
// przez CloudField.cs: r odległość od brzegu małych cumulusów, g światło
// nieba, b i a to samo dla dużych. Kwadrat powtarza się w poziomie.
layout(set = 0, binding = 26) uniform sampler3D cloudField;

// Bok małego i dużego pola, m. Szerszy niż w symulacji: chmury wyszły w niej
// za wąskie jak na swoją wysokość.
const vec2 FIELD_WIDE = vec2(11000.0, 14000.0);
const vec2 FIELD_HIGH = vec2(2880.0, 3840.0);   // m, wysokość
const float FIELD_LAYERS = 96.0;
const float FIELD_REACH = 300.0;                // m, najdalsza odległość

// Miejsce na powierzchni ciała w metrach na jednej z sześciu ścian: chmury
// mają wyraźny dół i górę, więc szum trójwymiarowy tu nie wystarczy. Przy
// krawędzi ściany kwadraty się nie schodzą, ale to kilka linii na planetę.
vec2 onFace(vec3 q) {
    vec3 size = abs(q);
    vec3 turned = size.x >= size.y && size.x >= size.z
        ? vec3(q.yz, q.x)
        : size.y >= size.z ? vec3(q.zx + 3e6, q.y) : vec3(q.xy - 3e6, q.z);
    return atan(turned.xy, vec2(abs(turned.z))) * length(q);
}

// Odległość od brzegu (m, dodatnia w środku) i światło nieba 0..1. up to
// wysokość nad podstawą, m, a tall 0 bierze małe chmury, 1 duże.
vec2 fieldAt(vec2 place, float up, float tall) {
    vec2 high = clamp(
        up / FIELD_HIGH, 0.5 / FIELD_LAYERS, 1.0 - 0.5 / FIELD_LAYERS);
    vec2 small = vec2(0.0);
    vec2 large = vec2(0.0);
    if (tall < 1.0) small = textureLod(
        cloudField, vec3(place / FIELD_WIDE.x, high.x), 0.0).rg;
    if (tall > 0.0) large = textureLod(
        cloudField, vec3(place / FIELD_WIDE.y, high.y), 0.0).ba;
    vec2 found = mix(small, large, tall);
    float over = up - mix(FIELD_HIGH.x, FIELD_HIGH.y, tall);
    return vec2(
        (found.x - 0.5) * 2.0 * FIELD_REACH - max(over, 0.0), found.y);
}

vec2 scattered(float number) {
    return fract(sin(number * vec2(127.1, 311.7)) * 43.7585);
}

// To samo pole, ale w każdej okolicy z innego miejsca kwadratu, żeby
// z wysoka nie było widać, że się powtarza. Na styku okolic oba kształty
// przechodzą w siebie.
vec2 cloudShape(vec2 place, float up, float tall) {
    float mixed = 9.0 * textureLod(
        noiseVolume, vec3(place / 190000.0, 0.37), 0.0).b;
    float number = floor(mixed);
    float part = smoothstep(0.42, 0.58, mixed - number);
    vec2 first = scattered(number) * 30000.0;
    vec2 second = scattered(number + 1.0) * 30000.0;
    if (part <= 0.0) return fieldAt(place + first, up, tall);
    if (part >= 1.0) return fieldAt(place + second, up, tall);
    return mix(
        fieldAt(place + first, up, tall),
        fieldAt(place + second, up, tall), part);
}

// Kłęby drobniejsze niż punkt pola, m w górę lub w dół od brzegu. Moduł
// gładkiej fali daje wypukłości z wąskimi szczelinami, jak na kalafiorze,
// a sama fala strzępy. puffy 1 to kłęby, 0 strzępy. Fale krótsze niż piksel
// wygasają.
float cloudLumps(vec3 q, float pixel, float puffy, bool detailed) {
    const vec4 MEAN = vec4(0.09);
    vec4 waves = vec4(
        textureLod(noiseVolume, q / 3400.0, 0.0).ba,
        detailed && pixel < 40.0
            ? textureLod(noiseVolume, q.yzx / 640.0, 0.0).ba : vec2(0.5));
    waves -= 0.5;
    vec4 lumps = mix(1.8 * waves, 2.0 * (abs(waves) - MEAN), 0.3 * puffy);
    // Długości tych fal to 425, 160, 80 i 30 m.
    vec4 seen = clamp(
        vec4(1.6) - pixel * vec4(0.004, 0.011, 0.022, 0.058), 0.0, 1.0);
    float sum = dot(lumps * seen, vec4(70.0, 150.0, 130.0, 110.0));
    if (detailed && pixel < 7.0) {
        vec2 fine = textureLod(noiseVolume, q.zxy / 118.0, 0.0).ba - 0.5;
        sum += dot(
            mix(1.8 * fine, 2.0 * (abs(fine) - MEAN.xy), 0.3 * puffy),
            vec2(90.0, 70.0) * clamp(1.6 - pixel * 0.2, 0.0, 1.0));
    }
    return sum;
}
