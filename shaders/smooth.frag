#version 450
#include "common.glsl"
#include "pass.glsl"

layout(set = 0, binding = 4) uniform sampler2D volume[3];
layout(set = 0, binding = 5) uniform sampler2D past[3];

layout(location = 0) in vec2 ndc;
layout(location = 0) out vec4 outNear;
layout(location = 1) out vec4 outFar;
layout(location = 2) out vec4 outThrough;

// Chmury liczą się w niższej rozdzielczości, ale każda klatka trafia w inne
// miejsce piksela. Tu z wielu klatek składa się obraz w pełnej: próbka
// zmienia ten piksel ekranu, w który trafiła, a inne czekają na swoją.
// Gdyby każda klatka dokładała się wszędzie, zostałaby rozmyta średnia.
const float LATEST = 0.16;      // udział klatki, która trafiła w sam piksel
const float LEAST = 0.012;      // i takiej, która trafiła daleko od niego
const float HIT = 0.8;          // jak szybko maleje z odległością
const float SOFT = 0.35;        // ile średniej z sąsiadów w nowej klatce
// W ruchu punkt nie doczeka się tylu trafień i zostałaby kratka.
const float MOVING_LEAST = 0.04;
const float MOVING_SOFT = 0.45;
const float LOOSE = 3.0;        // szerokość przedziału w odchyleniach

// Gdzie na poprzedniej klatce był punkt odległy o at na tym promieniu.
vec2 pastPlace(vec3 ray, float at) {
    vec3 p = ray * at + scene.moved;
    float depth = dot(p, cross(scene.pastUp, scene.pastRight));
    if (depth <= 0.0) return vec2(2.0);
    return vec2(
        dot(p, scene.pastRight) / scene.tanX,
        dot(p, scene.pastUp) / scene.tanY) / depth;
}

// Odczyt Catmulla-Roma w pięciu próbkach. Zwykły liniowy w ruchu rozmywa
// obraz co klatkę trochę bardziej.
vec4 sharpPast(int layer, vec2 place) {
    vec2 size = vec2(textureSize(past[0], 0));
    vec2 edge = 0.5 / size;
    vec2 at = place * size;
    vec2 middle = floor(at - 0.5) + 0.5;
    vec2 f = at - middle;
    vec2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f));
    vec2 w1 = 1.0 + f * f * (-2.5 + 1.5 * f);
    vec2 w2 = f * (0.5 + f * (2.0 - 1.5 * f));
    vec2 w3 = f * f * (-0.5 + 0.5 * f);
    vec2 w12 = w1 + w2;
    vec2 last = pass.previousUsed - edge;
    vec2 p0 = clamp((middle - 1.0) / size, edge, last);
    vec2 p12 = clamp((middle + w2 / w12) / size, edge, last);
    vec2 p3 = clamp((middle + 2.0) / size, edge, last);
    vec4 sum = texture(past[layer], p12) * w12.x * w12.y
        + texture(past[layer], vec2(p0.x, p12.y)) * w0.x * w12.y
        + texture(past[layer], vec2(p3.x, p12.y)) * w3.x * w12.y
        + texture(past[layer], vec2(p12.x, p0.y)) * w12.x * w0.y
        + texture(past[layer], vec2(p12.x, p3.y)) * w12.x * w3.y;
    float weight = w12.x * w12.y + (w0.x + w3.x) * w12.y
        + w12.x * (w0.y + w3.y);
    return sum / weight;
}

// Średnia z poprzednich klatek, przycięta do tego, co widać teraz wokół
// piksela; bez przycięcia za ruchem ciągnęłyby się smugi. here to miejsce
// w pikselach nowej klatki.
vec4 smoothed(
    int layer, vec2 here, vec2 place, float keep, float rough, float moving
) {
    ivec2 size = textureSize(volume[0], 0);
    ivec2 last = ivec2(pass.volumeUsed * vec2(size) + 0.5) - 1;
    ivec2 nearest = ivec2(floor(here));
    vec4 squares = vec4(0.0);
    vec4 now = vec4(0.0);
    // Rozmyta średnia. Zwykła jest stała w całym pikselu chmur, więc na
    // brzegu, który się porusza, i w przycinaniu zostawiałaby schodki.
    vec4 soft = vec4(0.0);
    float weights = 0.0;
    float closest = 1e3;            // kwadrat odległości, piksele ekranu
    vec2 finer = pass.smoothUsed * vec2(textureSize(past[0], 0))
        / (pass.volumeUsed * vec2(size));
    for (int i = 0; i < 9; i++) {
        ivec2 texel = nearest + ivec2(i % 3, i / 3) - 1;
        vec4 value =
            texelFetch(volume[layer], clamp(texel, ivec2(0), last), 0);
        vec2 apart = vec2(texel) + 0.5 - here;
        float weight = exp(-6.0 * dot(apart, apart));
        vec2 far = abs(apart);
        vec2 spline = mix(
            0.75 - far * far, 0.5 * (1.5 - far) * (1.5 - far),
            step(0.5, far));
        soft += value * spline.x * spline.y;
        squares += value * value * spline.x * spline.y;
        now += value * weight;
        weights += weight;
        closest = min(closest, dot(apart * finer, apart * finer));
    }
    now = mix(now / weights, soft, max(0.6 * rough, mix(SOFT, MOVING_SOFT, moving)));
    if (keep <= 0.0) return soft;

    vec4 range = LOOSE * sqrt(max(squares - soft * soft, 0.0))
        + 0.004 * abs(soft);
    vec4 before = clamp(sharpPast(layer, place), soft - range, soft + range);
    before = mix(before, soft, 0.2 * rough);
    return mix(before, now, max(
        mix(LEAST, MOVING_LEAST, moving), LATEST * exp(-HIT * closest)));
}

// Odległość najbliższej rzeczy wokół piksela, m. Brzeg chmury musi szukać
// swojej przeszłości razem z chmurą, a nie z niebem za nią, bo inaczej
// zostają za nim smugi.
float nearestAround(ivec2 texel, ivec2 last) {
    float at = 1e9;
    for (int i = 0; i < 9; i++) {
        ivec2 beside = texel + ivec2(i % 3, i / 3) - 1;
        at = min(at, texelFetch(
            volume[1], clamp(beside, ivec2(0), last), 0).a);
    }
    return exp2(at);
}

// Jak bardzo rwie się tu brzeg chmury, 0..1. W ruchu historia nie nadąża go
// wygładzić, więc trzeba to zrobić z sąsiadów.
float roughness(ivec2 texel, ivec2 last, float moving) {
    float sum = 0.0;
    float squares = 0.0;
    for (int i = 0; i < 9; i++) {
        ivec2 beside = texel + ivec2(i % 3, i / 3) - 1;
        float through = texelFetch(
            volume[2], clamp(beside, ivec2(0), last), 0).g;
        sum += through;
        squares += through * through;
    }
    float mean = sum / 9.0;
    float spread = sqrt(max(squares / 9.0 - mean * mean, 0.0));
    return smoothstep(0.06, 0.25, spread) * moving;
}

void main() {
    // Próbki tej klatki leżą obok środków swoich pikseli o sampleOffset.
    vec2 size = vec2(textureSize(volume[0], 0));
    vec2 onScreen = vec2(ndc.x, -ndc.y) * 0.5 + 0.5;
    vec2 here = onScreen * pass.volumeUsed * size - sampleOffset();
    ivec2 last = ivec2(pass.volumeUsed * size + 0.5) - 1;
    ivec2 nearest = clamp(ivec2(floor(here)), ivec2(0), last);

    vec2 before =
        pastPlace(cameraRay(ndc), nearestAround(nearest, last));
    bool visible = max(abs(before.x), abs(before.y)) < 1.0;
    float keep = visible ? pass.history : 0.0;
    vec2 place =
        placeIn(before, pass.previousUsed, vec2(textureSize(past[0], 0)));
    float moving = smoothstep(
        0.3, 2.0, length((before - ndc) * 0.5 * vec2(last)));
    float rough = roughness(nearest, last, moving);
    outNear    = max(smoothed(0, here, place, keep, rough, moving), 0.0);
    outFar     = smoothed(1, here, place, keep, rough, moving);
    outThrough = max(smoothed(2, here, place, keep, rough, moving), 0.0);
}
