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
// miejsce piksela. Tu z wielu klatek składa się obraz w pełnej.
const float LATEST = 0.10;      // udział klatki, która trafiła w sam piksel
const float LEAST = 0.02;       // i takiej, która trafiła daleko od niego
const float SOFT = 0.7;         // ile średniej z sąsiadów w nowej klatce
const float LOOSE = 2.5;        // szerokość przedziału w odchyleniach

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
    int layer, vec2 here, vec2 place, float keep, float rough
) {
    ivec2 size = textureSize(volume[0], 0);
    ivec2 last = ivec2(pass.volumeUsed * vec2(size) + 0.5) - 1;
    ivec2 nearest = ivec2(floor(here));
    vec4 sum = vec4(0.0);
    vec4 squares = vec4(0.0);
    vec4 now = vec4(0.0);
    // Rozmyta średnia. Zwykła jest stała w całym pikselu chmur i na brzegu,
    // który się porusza, zostawiałaby schodki.
    vec4 soft = vec4(0.0);
    float weights = 0.0;
    float closest = 0.0;
    for (int i = 0; i < 9; i++) {
        ivec2 texel = nearest + ivec2(i % 3, i / 3) - 1;
        vec4 value =
            texelFetch(volume[layer], clamp(texel, ivec2(0), last), 0);
        vec2 apart = vec2(texel) + 0.5 - here;
        float weight = exp(-3.0 * dot(apart, apart));
        vec2 far = abs(apart);
        vec2 spline = mix(
            0.75 - far * far, 0.5 * (1.5 - far) * (1.5 - far),
            step(0.5, far));
        soft += value * spline.x * spline.y;
        now += value * weight;
        weights += weight;
        closest = max(closest, weight);
        sum += value;
        squares += value * value;
    }
    vec4 mean = sum / 9.0;
    now = mix(now / weights, soft, max(rough, SOFT));
    if (keep <= 0.0) return now;

    vec4 range = LOOSE * sqrt(max(squares / 9.0 - mean * mean, 0.0))
        + 0.004 * abs(mean);
    vec4 before = clamp(sharpPast(layer, place), mean - range, mean + range);
    before = mix(before, soft, 0.5 * rough);
    return mix(before, now, mix(LEAST, LATEST, closest * closest));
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
float roughness(ivec2 texel, ivec2 last, vec2 before) {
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
    float moved = length((before - ndc) * 0.5 * vec2(last));
    return smoothstep(0.06, 0.25, spread) * smoothstep(0.3, 2.0, moved);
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
    float rough = roughness(nearest, last, before);
    outNear    = max(smoothed(0, here, place, keep, rough), 0.0);
    outFar     = smoothed(1, here, place, keep, rough);
    outThrough = max(smoothed(2, here, place, keep, rough), 0.0);
}
