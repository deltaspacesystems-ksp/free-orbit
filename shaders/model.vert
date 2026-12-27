#version 450
#include "common.glsl"
#include "pass.glsl"
#include "noise.glsl"
#include "noisevolume.glsl"
#include "atmosphere.glsl"
#include "shadow.glsl"
#include "cloudshadow.glsl"
#include "models.glsl"

layout(set = 0, binding = 10) uniform samplerCube colorMaps[MAX_MAPPED];

const uint BOULDER = 21u, CANOPY = 22u;     // jak w materials.glsl

const float NEAREST = 0.08;             // m przed kamerą

layout(location = 0) out vec3 outPoint;         // względem kamery, m
layout(location = 1) out vec3 outNormal;
layout(location = 2) out vec3 outLocal;         // w układzie modelu, m
layout(location = 3) out vec3 outLocalNormal;
layout(location = 4) out vec4 outPlace;
layout(location = 5) out vec4 outColor;
layout(location = 6) out vec3 outStar;          // światło gwiazdy
layout(location = 7) out vec3 outSky;
layout(location = 8) out vec3 outGround;        // odbite od gruntu
layout(location = 9) flat out uvec3 outKind;    // materiał i płyty, dm
layout(location = 10) flat out vec4 outExtra;   // żar, obrys, los, własny
layout(location = 11) flat out vec4 outTurn;

// Barwa gruntu pod głazem, z tej samej mapy co grunt.
vec3 groundTint(vec3 place) {
    Body body = scene.bodies[scene.bodyCount - 1];
    if (body.map < 0) return body.lowland;
    vec3 p = body.up * (body.radius + body.altitude) + place;
    vec3 color = body.mapTint
        * textureLod(colorMaps[body.map], toBody(body, p), 1.0).rgb;
    // Odcień całego ciała, bo kompresja mapy barwi ciemne miejsca.
    const vec3 weights = vec3(0.30, 0.59, 0.11);
    vec3 usual = body.lowland / max(dot(body.lowland, weights), 1e-3);
    return mix(color, usual * dot(color, weights), 0.7);
}

// Światło wokół modelu zmienia się powoli, więc wystarczy w wierzchołkach.
void lightAround(vec3 p) {
    int index = scene.bodyCount - 1;
    Body body = scene.bodies[index];
    vec3 center = body.up * (body.radius + body.altitude);
    vec3 up = normalize(center + p);
    float altitude = max(body.altitude + dot(p, body.up), 0.0);
    float sunHeight = dot(up, body.toStar);
    outStar = SUN * sunlight(body, altitude, sunHeight)
        * eclipse(index, p, body.toStar)
        * cloudShadow(
            index, up * (body.radius + altitude), altitude, sunHeight);
    // Bez atmosfery scaleHeight to 0, a światło gwiazd zostaje.
    float rarer = altitude / max(3.0 * body.scaleHeight, 1.0);
    outSky = NIGHT_SKY + skyLight(body, sunHeight) * exp(-rarer);
    float seen = body.radius / (body.radius + altitude);
    outGround = (outStar / PI * max(sunHeight, 0.0) + 0.5 * outSky)
        * 0.24 * seen * seen;
}

void main() {
    ModelVertex vertex = vertices[gl_VertexIndex];
    ModelInstance model = instances[gl_InstanceIndex];
    outLocal = vertex.point;
    outLocalNormal = unpackNormal(vertex.normal);
    outPoint = model.place
        + turned(model.rotation, swivelled(model, vertex.point))
            * model.scale;
    outNormal = turned(model.rotation, outLocalNormal);
    outPlace = surfacePlace(vertex);
    // Linka cieńsza niż piksel rwałaby się na kreski.
    if ((vertex.material & 255u) == CANOPY && outPlace.y < 0.0)
        outPoint += outNormal
            * max(0.6 * length(outPoint) * scene.pixelAngle - 0.02, 0.0);
    vec4 color = unpackUnorm4x8(vertex.color);
    outColor = vec4(color.rgb * color.rgb * model.tint, color.a);
    if ((vertex.material & 255u) == BOULDER)
        outColor.rgb *= groundTint(model.place);
    outKind = uvec3(
        vertex.material & 255u, vertex.material >> 8 & 255u,
        vertex.material >> 16 & 255u);
    if (gl_InstanceIndex >= mappedRange.x
        && gl_InstanceIndex < mappedRange.y) {
        outKind.z |= 256u;
        outColor.rgb = model.tint;
    }
    outExtra = vec4(model.heat, model.marked, model.seed, model.own);
    outTurn = model.rotation;
    lightAround(outPoint);

    // Odwrócona głębia: tuż przed kamerą 1, w nieskończoności 0.
    float depth = dot(outPoint, cross(scene.up, scene.right));
    gl_Position = vec4(
        dot(outPoint, scene.right) / scene.tanX,
        -dot(outPoint, scene.up) / scene.tanY,
        NEAREST, depth);
}
