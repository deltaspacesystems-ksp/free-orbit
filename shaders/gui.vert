#version 450
#include "gui.glsl"

layout(location = 0) out vec2 place;
layout(location = 1) out vec4 color;

// ImGui podaje kolory jak na ekranie, a karta miesza je liniowo.
vec3 linear(vec3 c) {
    return mix(
        c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)),
        greaterThan(c, vec3(0.04045)));
}

vec2 pairAt(uint start) {
    return vec2(
        uintBitsToFloat(vertices[start]),
        uintBitsToFloat(vertices[start + 1]));
}

void main() {
    uint number = push.first + gl_VertexIndex;
    uint index = indices[number / 2] >> (16 * (number & 1)) & 0xFFFFu;
    uint start = (push.vertices + index) * VERTEX;
    place = pairAt(start + 2);
    vec4 shown = unpackUnorm4x8(vertices[start + 4]);
    color = vec4(linear(shown.rgb), shown.a);
    gl_Position =
        vec4(pairAt(start) / push.screen * 2.0 - 1.0, 0.0, 1.0);
}
