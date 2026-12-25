#version 450
#include "pass.glsl"

layout(set = 0, binding = 7) uniform sampler2D sceneColor;
layout(set = 0, binding = 8) uniform sampler2D glow[2];

layout(location = 0) in vec2 ndc;
layout(location = 0) out vec4 outColor;

const float BRIGHTEST = 60.0;   // żeby jedna iskra nie zalała ekranu
const int REACH = 12;           // promień rozmycia w pikselach

// Średnia z ośmiu sąsiadów, ważona tak, żeby jasny piksel nie migotał.
vec3 shrink() {
    vec2 size = vec2(textureSize(sceneColor, 0));
    vec3 sum = vec3(0.0);
    float weights = 0.0;
    for (int i = 0; i < 16; i++) {
        vec2 offset = vec2(i % 4, i / 4) * 2.0 - 3.0;
        vec2 place = placeIn(ndc, pass.sceneUsed, size)
            + offset * pass.sceneUsed / size;
        vec3 color = min(
            texture(sceneColor, min(place, pass.sceneUsed)).rgb,
            vec3(BRIGHTEST));
        float weight = 1.0 / (1.0 + max(color.r, max(color.g, color.b)));
        sum += color * weight;
        weights += weight;
    }
    return sum / weights;
}

// Suma wąskiej i szerokiej poświaty, jak w oku i w obiektywie.
vec3 blur(int source, vec2 direction) {
    vec2 size = vec2(textureSize(glow[0], 0));
    vec2 place = gl_FragCoord.xy / size;
    vec3 sum = vec3(0.0);
    float weights = 0.0;
    for (int i = -REACH; i <= REACH; i++) {
        float far = float(i * i);
        float weight = exp(-far / 4.0) + 0.25 * exp(-far / 50.0);
        vec2 offset = direction * float(i) / size;
        sum += texture(glow[source], place + offset).rgb * weight;
        weights += weight;
    }
    return sum / weights;
}

void main() {
    vec3 color = pass.step == 0 ? shrink()
        : pass.step == 1 ? blur(0, vec2(1.0, 0.0))
        : blur(1, vec2(0.0, 1.0));
    outColor = vec4(color, 1.0);
}
