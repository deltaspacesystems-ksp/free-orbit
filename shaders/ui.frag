#version 450
#include "ui.glsl"
#include "noise.glsl"

layout(location = 0) in vec2 pixel;
layout(location = 1) flat in int number;
layout(location = 0) out vec4 outColor;

const float PI = 3.14159265;

// Ile piksela zakrywa kształt, którego brzeg jest o gap pikseli dalej.
float cover(float gap) { return clamp(0.5 - gap, 0.0, 1.0); }

// Warstwa front na warstwie back; kolory nie są przemnożone przez krycie.
vec4 over(vec4 front, vec4 back) {
    float alpha = front.a + back.a * (1.0 - front.a);
    vec3 sum = front.rgb * front.a + back.rgb * back.a * (1.0 - front.a);
    return vec4(sum / max(alpha, 1e-4), alpha);
}

// Całka z x przyciętego do 0..1.
float clamped(float x) {
    float inside = clamp(x, 0.0, 1.0);
    return 0.5 * inside * inside + max(x - 1.0, 0.0);
}

// Pole kawałka piksela na prawo od odcinka, ze znakiem kierunku; from i to
// liczone od rogu piksela. Suma po całym konturze to dokładne pokrycie
// piksela literą.
float areaRightOf(vec2 from, vec2 to) {
    float top = clamp(from.y, 0.0, 1.0);
    float bottom = clamp(to.y, 0.0, 1.0);
    if (top == bottom) return 0.0;
    float slope = (to.x - from.x) / (to.y - from.y);
    float first = from.x + (top - from.y) * slope;
    float last = from.x + (bottom - from.y) * slope;
    float left = abs(last - first) > 1e-3
        ? (clamped(last) - clamped(first)) / (last - first)
        : clamp(0.5 * (first + last), 0.0, 1.0);
    return (bottom - top) * (1.0 - left);
}

float gapToLine(vec2 p, vec2 from, vec2 to) {
    vec2 along = to - from;
    vec2 off = p - from;
    float at = clamp(
        dot(off, along) / max(dot(along, along), 1e-6), 0.0, 1.0);
    return length(off - along * at);
}

vec4 glyph(Shape shape) {
    vec2 p = pixel - shape.place.xy;
    vec2 corner = p - 0.5;
    float nearest = 1e9;
    float area = 0.0;
    for (int i = 0; i < int(shape.b); i++) {
        vec4 line = strokes[int(shape.a) + i] * shape.c;
        nearest = min(nearest, gapToLine(p, line.xy, line.zw));
        area += areaRightOf(line.xy - corner, line.zw - corner);
    }
    bool filled = shape.edge.x <= 0.0;
    float gap = nearest - shape.edge.x;
    float covered = filled ? min(abs(area), 1.0) : cover(gap);
    // Miękki cień wokół liter, żeby było je widać na jasnym niebie.
    float reach = 2.0 + 0.35 * shape.c;
    float shadow = shape.edge.y * shape.color.a
        * pow(clamp(1.0 - gap / reach, 0.0, 1.0), 2.0);
    return over(
        vec4(shape.color.rgb, shape.color.a * covered),
        vec4(0.0, 0.0, 0.0, shadow));
}

vec4 box(Shape shape) {
    vec2 halfSize = shape.place.zw * 0.5;
    vec2 p = pixel - shape.place.xy;
    vec2 off = abs(p - halfSize) - halfSize + shape.a;
    float gap = length(max(off, 0.0)) + min(max(off.x, off.y), 0.0) - shape.a;
    vec2 part = smoothstep(0.0, 1.0, p / shape.place.zw);
    float kept = mix(shape.edge.x, shape.edge.y, part.x)
        * mix(shape.edge.z, shape.edge.w, part.y);
    // Szum zamiast pasów na długich przejściach.
    float dither = hash(ivec3(gl_FragCoord.xy, 1)) - 0.5;
    kept += kept < 1.0 ? dither / 120.0 : 0.0;
    return vec4(shape.color.rgb, shape.color.a * kept * cover(gap));
}

vec4 arc(Shape shape) {
    float radius = shape.place.z * 0.5 - shape.c * 0.5;
    vec2 off = pixel - shape.place.xy - shape.place.zw * 0.5;
    float middle = (shape.a + shape.b) * 0.5;
    float reach = abs(shape.b - shape.a) * 0.5;
    // Obrót, po którym środek łuku jest u góry.
    float s = sin(middle);
    float c = cos(middle);
    vec2 turned = vec2(off.x * c + off.y * s, off.x * s - off.y * c);
    turned.x = abs(turned.x);
    float angle = atan(turned.x, turned.y);
    vec2 end = radius * vec2(sin(reach), cos(reach));
    float gap = angle < reach
        ? abs(length(off) - radius)
        : length(turned - end);
    return vec4(shape.color.rgb, shape.color.a * cover(gap - shape.c * 0.5));
}

// Linia o szerokości width pikseli tam, gdzie value jest całkowite.
float lineAt(float value, float width) {
    float gap = abs(value - round(value)) / max(fwidth(value), 1e-5);
    return cover(gap - width * 0.5);
}

// Kula, na której wymalowano niebo, grunt i siatkę stopni. Patrzymy na nią
// tak, jak załoga patrzy przez nos rakiety.
vec4 ball(Shape shape) {
    float radius = shape.place.z * 0.5;
    vec2 off = (pixel - shape.place.xy - radius) / radius;
    float fromCenter = length(off);
    float depth = sqrt(max(1.0 - fromCenter * fromCenter, 0.0));
    // W układzie statku: +X w prawo, +Z w górę, +Y to nos.
    vec3 ship = vec3(off.x, depth, -off.y);
    vec4 q = shape.edge;
    vec3 v = ship
        + 2.0 * cross(q.xyz, cross(q.xyz, ship) + q.w * ship);

    // W układzie miejsca: +X wschód, +Y północ, +Z góra.
    float pitch = asin(clamp(v.z, -1.0, 1.0)) * 180.0 / PI;
    float heading = atan(v.x, v.y) * 180.0 / PI;
    const vec3 sky = vec3(0.085, 0.088, 0.095);
    const vec3 soil = vec3(0.010);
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
    vec3 color = mix(mix(soil, sky, above), ink, marks);
    // Sam horyzont jest najjaśniejszą linią.
    color = mix(color, ink, lineAt(pitch / 180.0, 1.6));
    // Ciemnienie ku brzegowi robi z koła kulę.
    color *= 0.35 + 0.65 * depth;
    float gap = (fromCenter - 1.0) * radius;
    return vec4(color, shape.color.a * cover(gap));
}

void main() {
    Shape shape = shapes[number];
    switch (shape.kind) {
        case GLYPH: outColor = glyph(shape); break;
        case BOX: outColor = box(shape); break;
        case ARC: outColor = arc(shape); break;
        default: outColor = ball(shape); break;
    }
    if (outColor.a <= 0.0) discard;
}
