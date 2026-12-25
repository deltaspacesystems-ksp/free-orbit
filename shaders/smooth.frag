#version 450
#include "common.glsl"
#include "pass.glsl"

layout(set = 0, binding = 4) uniform sampler2D volume[3];
layout(set = 0, binding = 5) uniform sampler2D past[3];

layout(location = 0) in vec2 ndc;
layout(location = 0) out vec4 outNear;
layout(location = 1) out vec4 outFar;
layout(location = 2) out vec4 outThrough;

const float KEEP = 0.94;        // ile zostaje z poprzednich klatek
const float LOOSE = 1.25;       // szerokość przedziału w odchyleniach

// Gdzie na poprzedniej klatce był punkt odległy o at na tym promieniu.
vec2 pastPlace(vec3 ray, float at) {
    vec3 p = ray * at + scene.moved;
    float depth = dot(p, cross(scene.pastUp, scene.pastRight));
    if (depth <= 0.0) return vec2(2.0);
    return vec2(
        dot(p, scene.pastRight) / scene.tanX,
        dot(p, scene.pastUp) / scene.tanY) / depth;
}

// Średnia z poprzednich klatek, przycięta do tego, co widać teraz wokół
// piksela; bez przycięcia za ruchem ciągnęłyby się smugi.
vec4 smoothed(int layer, vec2 place, float keep) {
    ivec2 size = textureSize(volume[0], 0);
    ivec2 last = ivec2(pass.volumeUsed * vec2(size) + 0.5) - 1;
    ivec2 here = ivec2(gl_FragCoord.xy);
    vec4 sum = vec4(0.0);
    vec4 squares = vec4(0.0);
    for (int i = 0; i < 9; i++) {
        ivec2 texel = clamp(here + ivec2(i % 3, i / 3) - 1, ivec2(0), last);
        vec4 value = texelFetch(volume[layer], texel, 0);
        sum += value;
        squares += value * value;
    }
    // Szum próbek jest tak ułożony, że znosi się w kwadracie 3 x 3.
    vec4 mean = sum / 9.0;
    vec4 now = mix(texelFetch(volume[layer], here, 0), mean, 0.4);
    if (keep <= 0.0) return now;

    vec4 range = LOOSE * sqrt(max(squares / 9.0 - mean * mean, 0.0))
        + 0.004 * abs(mean);
    vec4 before = texture(past[layer], place);
    return mix(now, clamp(before, mean - range, mean + range), keep);
}

void main() {
    float at = exp2(texelFetch(volume[1], ivec2(gl_FragCoord.xy), 0).a);
    vec2 before = pastPlace(cameraRay(ndc), at);
    bool visible = max(abs(before.x), abs(before.y)) < 1.0;
    float keep = visible ? pass.history * KEEP : 0.0;
    vec2 place =
        placeIn(before, pass.previousUsed, vec2(textureSize(past[0], 0)));
    outNear    = smoothed(0, place, keep);
    outFar     = smoothed(1, place, keep);
    outThrough = smoothed(2, place, keep);
}
