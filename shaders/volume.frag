#version 450
#include "common.glsl"
#include "pass.glsl"
#include "noisevolume.glsl"
#include "atmosphere.glsl"
#include "medium.glsl"
#include "clouds.glsl"
#include "noise.glsl"
#include "lightning.glsl"
#include "shadow.glsl"
#include "cloudshadow.glsl"
#include "cloudmarch.glsl"
#include "rain.glsl"
#include "air.glsl"
#include "rocketspace.glsl"
#include "smoke.glsl"
#include "relief.glsl"
#include "terrain.glsl"
#include "ringdepth.glsl"
#include "gasflow.glsl"
#include "gasclouds.glsl"

layout(location = 0) in vec2 ndc;
layout(location = 0) out vec4 outNear;      // światło i przezroczystość
layout(location = 1) out vec4 outFar;       // światło i log2 odległości
layout(location = 2) out vec4 outThrough;   // co zostaje ze światła tła;
                                            // w a tylko przez chmury

void main() {
    overcast = storm.y;
    int index = scene.bodyCount - 1;
    Body body = scene.bodies[index];
    vec3 ray = cameraRay(
        ndc + sampleOffset() * vec2(dFdx(ndc.x), dFdy(ndc.y)));
    vec3 center = body.up * (body.radius + body.altitude);
    float shift = jitter(pass.frameNumber);
    float split = rocketPlane(ray);
    float entry, leave;
    float ground = hitGround(body, ray, cloudPixel(1.0));

    Medium medium = combine(
        marchClouds(index, center, ray, ground, split, shift),
        marchSmoke(index, center, ray, ground, split, shift));
    medium = combine(
        medium, marchGas(index, center, ray, ground, split, shift));
    medium = combine(
        medium, marchRain(index, center, ray, ground, split, shift));
    Air air = Air(vec3(0.0), vec3(1.0), vec3(1.0));
    float veilAt = NEVER;
    vec4 veil = vec4(0.0, 0.0, 0.0, 1.0);
    if (body.atmosphereTop > 0.0
        && hitSphere(body, body.atmosphereTop, ray, entry, leave)
        && leave > 0.0
    ) {
        veil = cirrus(index, center, ray, ground, veilAt);
        // Powietrze jest gładkie, więc próbki skaczą o połowę mniej: na
        // telefonie szum układał się w tkaninę na niebie.
        air = marchAir(
            index, center, ray, max(entry, 0.0), min(leave, ground),
            medium.at, medium.through, mix(0.5, shift, 0.5));
    }

    // Światło odbite w powietrzu wiele razy oddaje dali błękit, który zabrało
    // jej pierwsze odbicie. Bez tego odległe chmury byłyby różowe.
    vec3 beforeCloud = grayed(air.beforeCloud, 0.7);
    vec3 near = medium.near * beforeCloud;
    vec3 far = air.scattered + medium.far * beforeCloud;
    vec3 through = air.through * medium.through;
    if (veilAt > medium.at || medium.at >= NEVER) {
        far += veil.rgb * grayed(through, 0.7);
    } else {
        near = near * veil.a;
        far = far * veil.a + veil.rgb;
    }
    through *= veil.a;

    // Dokąd sięgnąć w poprzedniej klatce: do tego, co najbardziej widać.
    bool solid = medium.through < 0.6;
    float behind = min(ground, veilAt);
    // Samo powietrze najmocniej świeci tam, gdzie promień mija ciało
    // najbliżej.
    float passing =
        max(-dot(ray, body.up) * (body.radius + body.altitude), 1e6);
    float at = solid ? medium.at : behind < NEVER ? behind : passing;
    outNear    = vec4(near, medium.nearThrough);
    outFar     = vec4(far, log2(max(at, 0.1)));
    outThrough = vec4(through, medium.through);
}
