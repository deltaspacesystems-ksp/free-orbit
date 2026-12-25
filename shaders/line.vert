#version 450
#include "common.glsl"

layout(set = 0, binding = 1, std430) readonly buffer Points {
    vec4 points[];      // xyz względem kamery, w = krycie
};
layout(push_constant) uniform Push {
    vec4 color;
    vec2 screen;        // piksele
    float width;        // piksele
} push;
layout(location = 0) out vec3 position;
layout(location = 1) out float alpha;
layout(location = 2) noperspective out float across;    // piksele od osi

// Odcinek między dwoma punktami łamanej, jako prostokąt zwrócony do kamery.
void main() {
    vec4 a = points[gl_InstanceIndex];
    vec4 b = points[gl_InstanceIndex + 1];
    vec3 forward = cross(scene.up, scene.right);
    float depthA = dot(a.xyz, forward);
    float depthB = dot(b.xyz, forward);
    float nearest = 1e-4 * max(length(a.xyz), length(b.xyz));
    // Część za kamerą trzeba obciąć, bo jej rzut wychodzi odwrócony.
    if (max(depthA, depthB) <= nearest) {
        gl_Position = vec4(0.0);
        return;
    }
    vec4 start = depthA < nearest
        ? mix(a, b, (nearest - depthA) / (depthB - depthA)) : a;
    vec4 end = depthB < nearest
        ? mix(b, a, (nearest - depthB) / (depthA - depthB)) : b;

    mat2x3 axes = mat2x3(scene.right / scene.tanX, -scene.up / scene.tanY);
    vec2 from = start.xyz * axes / max(depthA, nearest) * push.screen;
    vec2 to = end.xyz * axes / max(depthB, nearest) * push.screen;
    vec2 along = to - from;
    along = dot(along, along) > 1e-8 ? normalize(along) : vec2(1.0, 0.0);

    bool atEnd = (gl_VertexIndex & 1) == 1;
    float side = (gl_VertexIndex >> 1) == 1 ? 1.0 : -1.0;
    float reach = push.width * 0.5 + 1.0;
    vec4 point = atEnd ? end : start;
    position = point.xyz;
    alpha = point.w;
    across = side * reach;
    float depth = max(atEnd ? depthB : depthA, nearest);
    vec2 place = (atEnd ? to : from)
        + vec2(-along.y, along.x) * across * 2.0;
    gl_Position =
        vec4(place / push.screen * depth, depth * 0.5, depth);
}
