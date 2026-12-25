#version 450
#include "common.glsl"
#include "noise.glsl"
#include "noisevolume.glsl"
#include "clouds.glsl"

layout(location = 0) out vec2 ndc;      // -1..1, y rośnie w górę

// Pogoda przy kamerze, wspólna dla całego obrazu: deszcz 0..1, zachmurzenie
// 0..1, jasność pioruna i jego los.
layout(location = 1) flat out vec4 storm;
layout(location = 2) flat out vec3 strike;  // piorun u podstawy chmury, m

const float BOLT_EVERY = 2.3;               // s
const float NEAREST_BOLT = 2500.0;          // m
const float FARTHEST_BOLT = 20000.0;

// Jedno wyładowanie to kilka błysków tym samym kanałem.
float flicker(float age) {
    if (age < 0.0) return 0.0;
    return exp(-age * 14.0)
        + 0.8 * step(0.12, age) * exp(-(age - 0.12) * 16.0)
        + 0.5 * step(0.31, age) * exp(-(age - 0.31) * 12.0);
}

// Losuje miejsce i chwilę uderzenia; bije tylko z burzowej chmury.
void addLightning(Body body, vec3 center) {
    float beat = scene.clock / BOLT_EVERY;
    ivec3 slot = ivec3(int(floor(beat)), 0, 71);
    float light = flicker((fract(beat) - 0.7 * hash(slot)) * BOLT_EVERY);
    if (light < 0.01) return;

    float turn = 6.2832 * hash(slot + 5);
    float reach = mix(NEAREST_BOLT, FARTHEST_BOLT, hash(slot + 9));
    vec3 east = normalize(cross(body.pole, body.up));
    vec3 aside = east * cos(turn) + cross(body.up, east) * sin(turn);
    float drop = reach * reach / (2.0 * body.radius);
    strike = aside * reach
        - body.up * (body.altitude - body.cloudBottom + drop);
    float charged =
        weatherAt(body, upwind(body, center + strike), 300.0).storm;
    storm.z = light * smoothstep(0.15, 0.5, charged);
    storm.w = hash(slot + 17);
}

// Jeden trójkąt zakrywający cały ekran.
void main() {
    vec2 corner = vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2);
    vec2 position = corner * 2.0 - 1.0;
    gl_Position = vec4(position, 0.0, 1.0);
    ndc = vec2(position.x, -position.y);

    storm = vec4(0.0);
    strike = vec3(0.0);
    Body body = scene.bodies[scene.bodyCount - 1];
    if (body.cloudExtinction <= 0.0 || body.altitude > 3.0 * body.cloudTop)
        return;
    vec3 center = body.up * (body.radius + body.altitude);
    Weather here = weatherAt(body, upwind(body, center), 60.0);
    float under = 1.0 - smoothstep(
        body.cloudBottom, body.cloudBottom + 1500.0, body.altitude);
    storm.x = here.rain * under;
    storm.y = smoothstep(0.75, 1.0, here.coverage) * under;
    addLightning(body, center);
}
