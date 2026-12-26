#version 450
#include "common.glsl"
#include "noisevolume.glsl"
#include "atmosphere.glsl"
#include "cloudfield.glsl"
#include "clouds.glsl"
#include "shadow.glsl"

layout(location = 0) in vec2 ndc;
layout(location = 0) out vec4 outColor;

const int SHADOW_STEPS = 7;
const float DEEPEST = 25000.0;      // m, najdłuższa droga przez chmury

// Dokąd po promieniu światła jest do podanej wysokości. offset to początek
// promienia względem punktu gruntu pod kamerą. Wzór bez odejmowania dużych
// liczb, bo float gubiłby metry.
float wayUp(Body body, vec3 offset, float altitude) {
    float b = body.radius * dot(body.up, body.toStar)
        + dot(offset, body.toStar);
    float c = 2.0 * body.radius * (dot(body.up, offset) - altitude)
        + dot(offset, offset) - altitude * altitude;
    float root = sqrt(max(b * b - c, 0.0));
    return b > 0.0 ? -c / (b + root) : root - b;
}

void main() {
    outColor = vec4(1.0);
    Body body = scene.bodies[scene.bodyCount - 1];
    float sunHeight = dot(body.up, body.toStar);
    if (body.cloudExtinction <= 0.0 || sunHeight < -0.1) return;

    vec2 toEdge = 1.001 - abs(ndc);
    vec2 place = shadowScale(body) * ndc / toEdge;
    // Ile metrów ma punkt mapy; daleko od środka coraz więcej.
    vec2 texel = shadowScale(body) / (toEdge * toEdge) * fwidth(ndc);
    float pixel = max(60.0, max(texel.x, texel.y));
    vec3 offset = shadowAxes(body.toStar) * place;
    float from = wayUp(body, offset, body.cloudBottom);
    vec3 start = body.up * body.radius + offset;
    vec3 low = start + body.toStar * (from + 500.0);
    Weather weather = weatherAt(body, upwind(body, low), pixel);
    // Próbki tylko do szczytu tych chmur, bo w niską warstwę mało która by
    // trafiła.
    float ceiling = mix(
        body.cloudBottom, body.cloudTop, cloudRoof(body, weather));
    float to = min(wayUp(body, offset, ceiling), from + DEEPEST);

    float sum = 0.0;
    for (int i = 0; i < SHADOW_STEPS; i++) {
        float at = mix(from, to, (float(i) + 0.5) / SHADOW_STEPS);
        sum += cloudDensity(
            body, start + body.toStar * at, weather, pixel, false);
    }
    float depth = sum / SHADOW_STEPS * (to - from) * body.cloudExtinction;
    if (weather.middle > 0.02 && body.cloudTop > MIDDLE_BASE) {
        // Cienka warstwa mieści się między próbkami, więc ma własną.
        float middle = MIDDLE_BASE + 0.5 * MIDDLE_THICK;
        vec3 there = start + body.toStar * wayUp(body, offset, middle);
        depth += 0.6 * MIDDLE_THICK * body.cloudExtinction * middleClouds(
            body, upwind(body, there), weather, cloudLevel(body, there),
            min(pixel, 90.0)) / max(sunHeight, 0.15);
    }
    // Gruba chmura rozprasza światło w dół, więc cień nie jest czarny.
    outColor.r = mix(0.14, 1.0, exp(-depth * 0.3));
}
