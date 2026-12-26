#version 450
#include "gui.glsl"
#include "noise.glsl"

layout(location = 0) in vec2 place;
layout(location = 1) in vec4 color;
layout(location = 0) out vec4 outColor;

layout(set = 0, binding = 16, std430) readonly buffer Letters {
    uint letters[];     // atlas ImGui, cztery piksele na liczbę
};

const float PI = 3.14159265;
const int SIDE = 2048;      // bok atlasu, jak AtlasSide w Gui.cs

// Ile piksela zakrywa kształt, którego brzeg jest o gap pikseli dalej.
float cover(float gap) { return clamp(0.5 - gap, 0.0, 1.0); }

float letterAt(ivec2 texel) {
    texel = clamp(texel, ivec2(0), ivec2(SIDE - 1));
    int number = texel.y * SIDE + texel.x;
    return float(letters[number >> 2] >> (8 * (number & 3)) & 0xFFu) / 255.0;
}

// Atlas leży w zwykłym buforze, więc wygładzanie jest tutaj.
float letter(vec2 at) {
    at = at * float(SIDE) - 0.5;
    ivec2 corner = ivec2(floor(at));
    vec2 part = at - vec2(corner);
    return mix(
        mix(letterAt(corner), letterAt(corner + ivec2(1, 0)), part.x),
        mix(letterAt(corner + ivec2(0, 1)), letterAt(corner + 1), part.x),
        part.y);
}

// Ile koloru zostaje: paint to lewo, prawo, góra i dół.
float shade() {
    // Ponad 1 znaczy, że zaczyna gasnąć dopiero dalej od krawędzi.
    float kept = smoothstep(
            0.0, 1.0, mix(push.paint.x, push.paint.y, place.x))
        * smoothstep(0.0, 1.0, mix(push.paint.z, push.paint.w, place.y));
    // Szum zamiast pasów na długich przejściach.
    float dither = hash(ivec3(gl_FragCoord.xy, 1)) - 0.5;
    return kept < 1.0 ? kept + dither / 120.0 : kept;
}

// Linia o szerokości width pikseli tam, gdzie value jest całkowite.
float lineAt(float value, float width) {
    float gap = abs(value - round(value)) / max(fwidth(value), 1e-5);
    return cover(gap - width * 0.5);
}

// Kula, na której wymalowano niebo, grunt i siatkę stopni. Patrzymy na nią
// tak, jak załoga patrzy przez nos rakiety.
vec4 ball() {
    // Prostokąt wystaje o piksel poza kulę, na wygładzony brzeg.
    float radius = 0.5 / fwidth(place.x) - 1.0;
    vec2 off = (place * 2.0 - 1.0) * (radius + 1.0) / radius;
    float fromCenter = length(off);
    float depth = sqrt(max(1.0 - fromCenter * fromCenter, 0.0));
    // W układzie statku: +X w prawo, +Z w górę, +Y to nos.
    vec3 ship = vec3(off.x, depth, -off.y);
    vec4 q = push.paint;
    vec3 v = ship
        + 2.0 * cross(q.xyz, cross(q.xyz, ship) + q.w * ship);

    // W układzie miejsca: +X wschód, +Y północ, +Z góra.
    float pitch = asin(clamp(v.z, -1.0, 1.0)) * 180.0 / PI;
    float heading = atan(v.x, v.y) * 180.0 / PI;
    const vec3 sky = vec3(0.175, 0.170, 0.155);
    const vec3 soil = vec3(0.008);
    const vec3 ink = vec3(0.80);
    float edge = max(fwidth(pitch), 1e-4);
    float above = clamp(pitch / edge + 0.5, 0.0, 1.0);

    // Przy biegunach południki się zbiegają, więc tam ich nie ma.
    float meridians = abs(pitch) < 80.0 && abs(heading) < 179.0
        ? lineAt(heading / 30.0, 1.0) : 0.0;
    // Drobna podziałka co 10 stopni, tylko przy południkach.
    float beside = abs(heading / 30.0 - round(heading / 30.0)) * 30.0;
    float ticks = beside * cos(radians(pitch)) < 4.0
        ? lineAt(pitch / 10.0, 1.0) : 0.0;
    float circles = lineAt(pitch / 30.0, 1.0);
    float marks = max(0.22 * max(meridians, circles), 0.45 * ticks);
    vec3 seen = mix(mix(soil, sky, above), ink, marks);
    // Sam horyzont jest najjaśniejszą linią.
    seen = mix(seen, ink, lineAt(pitch / 180.0, 1.6));
    // Ciemnienie ku brzegowi robi z koła kulę.
    seen *= 0.35 + 0.65 * depth;
    float gap = (fromCenter - 1.0) * radius;
    return vec4(seen, color.a * cover(gap));
}

void main() {
    switch (push.kind) {
        case ATLAS:
            outColor = vec4(color.rgb, color.a * letter(place));
            break;
        case SHADE:
            outColor = vec4(color.rgb, color.a * max(shade(), 0.0));
            break;
        default:
            outColor = ball();
            break;
    }
}
