#version 450
#include "ui.glsl"

layout(push_constant) uniform Push { vec2 screen; } push;
layout(location = 0) out vec2 pixel;
layout(location = 1) flat out int number;

void main() {
    Shape shape = shapes[gl_InstanceIndex];
    // Zapas na wygładzenie, a przy znakach na akcenty, ogonki i cień.
    vec2 spare = shape.kind == GLYPH
        ? vec2(0.4, 0.6) * shape.c + 2.0
        : vec2(2.0);
    vec2 corner = vec2(gl_VertexIndex & 1, gl_VertexIndex >> 1);
    pixel = mix(
        shape.place.xy - spare,
        shape.place.xy + shape.place.zw + spare, corner);
    number = gl_InstanceIndex;
    gl_Position = vec4(pixel / push.screen * 2.0 - 1.0, 0.0, 1.0);
}
