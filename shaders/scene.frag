#version 450
#include "common.glsl"
#include "pass.glsl"

// Chmury, dym i powietrze najbliższego ciała, z przebiegu Smooth: światło
// sprzed rakiety, zza niej i to, co zostaje ze światła tła.
layout(set = 0, binding = 6) uniform sampler2D volume[3];

// Siatki z przebiegu model.frag.
layout(set = 0, binding = 21) uniform sampler2D modelImages[2];

// To, co uzbierało się wzdłuż promienia od najdalszego ciała.
struct Pixel {
    vec3 color;
    vec3 sky;           // samo światło atmosfery, gasi gwiazdy tła
    float hit;          // odległość tego, co nieprzezroczyste
};

#include "noise.glsl"
#include "noisevolume.glsl"
#include "atmosphere.glsl"
#include "medium.glsl"
#include "cloudfield.glsl"
#include "clouds.glsl"
#include "lightning.glsl"
#include "shadow.glsl"
#include "cloudshadow.glsl"
#include "cloudmarch.glsl"
#include "models.glsl"
#include "modelshade.glsl"
#include "rain.glsl"
#include "air.glsl"
#include "rocketspace.glsl"
#include "rocket.glsl"
#include "plume.glsl"
#include "plasma.glsl"
#include "relief.glsl"
#include "terrain.glsl"
#include "siteplan.glsl"
#include "ground.glsl"
#include "water.glsl"
#include "trees.glsl"
#include "ringdepth.glsl"
#include "gasflow.glsl"
#include "gasclouds.glsl"
#include "ringrocks.glsl"
#include "rings.glsl"
#include "groundlight.glsl"
#include "stars.glsl"

layout(location = 0) in vec2 ndc;
layout(location = 0) out vec4 outColor;

// Dalekie ciało jest małe na ekranie, więc jego powietrze i chmury liczą
// się od razu w pełnej rozdzielczości.
void addDistantAir(int index, vec3 ray, float ground, inout Pixel pixel) {
    Body body = scene.bodies[index];
    float entry, leave;
    if (body.atmosphereTop <= 0.0) return;
    if (!hitSphere(body, body.atmosphereTop, ray, entry, leave)) return;
    if (leave <= 0.0) return;
    vec3 center = body.up * (body.radius + body.altitude);
    Medium clouds = body.deckDepth > 0.0
        ? marchGas(index, center, ray, ground, 0.0, 0.5)
        : marchClouds(index, center, ray, ground, 0.0, 0.5);
    Air air = marchAir(
        index, center, ray, max(entry, 0.0), min(leave, ground),
        clouds.at, clouds.through, 0.5);
    vec3 added = air.scattered + clouds.far * air.beforeCloud;
    vec3 through = air.through * clouds.through;
    pixel.color = pixel.color * through + added;
    pixel.sky = pixel.sky * through + added + (1.0 - clouds.through);
}

// Czy promień na pewno omija ciało razem z powietrzem i pierścieniami.
// Czyta tylko kilka pól, bo kopia całego Body dla każdego z ciał kosztowała
// połowę czasu tego przebiegu.
bool missesBody(int index, vec3 ray) {
    if (scene.bodies[index].kind == STAR) return false;     // ma poświatę
    float radius = scene.bodies[index].radius;
    float apart = radius + scene.bodies[index].altitude;
    float reach = max(
        radius + max(
            scene.bodies[index].atmosphereTop,
            scene.bodies[index].highestGround),
        scene.bodies[index].ringOuter) * 1.01;
    if (apart <= reach) return false;
    float slope = dot(ray, scene.bodies[index].up);
    vec3 aside = (scene.bodies[index].up - ray * slope) * apart;
    reach += apart * (scene.pixelAngle + 1e-6);
    return slope > 0.0 || dot(aside, aside) > reach * reach;
}

// Ciało zasłania to, co za nim, a jego atmosfera to przygasza.
void drawBody(int index, vec3 ray, inout Pixel pixel) {
    Body body = scene.bodies[index];
    if (body.kind == STAR) {
        pixel.color = shadeStar(body, ray, pixel.color, pixel.hit);
        return;
    }
    float ground = hitGround(body, ray, scene.pixelAngle);
    if (ground < NEVER) {
        pixel.hit = min(pixel.hit, ground);
        pixel.color = shadeGround(index, ray, ground);
        pixel.sky = vec3(0.0);
    }
    if (index < scene.bodyCount - 1)
        addDistantAir(index, ray, ground, pixel);
    drawRings(body, ray, ground, pixel);
}

// Płomień i wybuch rakiety na tle behind, za bliższą częścią chmur i dymu:
// near to jej światło i przezroczystość, a limit odległość tego, co zasłania.
vec3 drawFire(vec3 worldRay, vec3 behind, vec4 near, float limit) {
    vec3 origin = toRocket(ship.rocket);
    vec3 ray = toRocket(worldRay);
    if (ship.crashAge >= 0.0) return addExplosion(behind, origin, ray);
    float shift = jitter(pass.frameNumber);
    vec3 up = toRocket(scene.bodies[scene.bodyCount - 1].up);
    vec4 fire = plumeLight(origin, ray, up, limit, shift);
    return behind * mix(1.0, fire.a, near.a) + near.a * fire.rgb;
}

// Części i budynki z ich siatek: krycie i odległość.
struct Models {
    vec4 light;         // rgb pomnożone przez krycie a
    float at;           // m, NEVER = nic tu nie ma
};

Models modelsHere(float ground) {
    ivec2 pixel = ivec2(gl_FragCoord.xy);
    vec4 light = texelFetch(modelImages[0], pixel, 0);
    if (light.a <= 0.0) return Models(vec4(0.0), NEVER);
    float at = texelFetch(modelImages[1], pixel, 0).r / light.a;
    // Siatka leżąca na gruncie wygrywa z nim mimo błędów zaokrągleń.
    if (at > ground * 1.0005 + 0.3) return Models(vec4(0.0), NEVER);
    return Models(light, at);
}

// Rakiety innych graczy o numerach od first do last. Chmury zapisane są
// tylko przed i za własną, więc dla cudzych liczy się ich odległość.
vec3 drawFleet(
    int first, int last, vec3 ray, vec3 color, vec4 near, vec4 far,
    vec3 through, float limit
) {
    for (int i = first; i < last; i++) {
        ship = fleet.ships[i];
        bool behindClouds = length(ship.rocket) > exp2(far.a);
        vec4 veil = behindClouds
            ? vec4(near.rgb + far.rgb, dot(through, vec3(0.333)))
            : near;
        color = drawFire(ray, color, veil, limit);
    }
    if (last > first) ship = ownShip();
    return color;
}

// Skąd czytać chmury i powietrze. Mają większe piksele niż grunt, więc tuż
// przy horyzoncie niebo mogłoby trafić na piksel gruntu, i na odwrót.
vec2 volumePlace(vec3 ray) {
    const float margin = 1.5;       // w pikselach chmur
    Body body = scene.bodies[scene.bodyCount - 1];
    float altitude = max(body.altitude, 0.0);
    float tangent = sqrt(altitude * (2.0 * body.radius + altitude));
    float fromCenter = acos(clamp(-dot(ray, body.up), -1.0, 1.0));
    float aboveHorizon =
        (fromCenter - atan(body.radius, tangent)) / cloudPixel(1.0);
    float missing = max(margin - abs(aboveHorizon), 0.0);

    vec2 size = vec2(textureSize(volume[0], 0));
    vec2 up = vec2(dot(body.up, scene.right), dot(body.up, scene.up));
    vec2 aside = up / max(length(up), 1e-3) * sign(aboveHorizon);
    vec2 pixel = 2.0 / (size * pass.volumeUsed);
    // Chmura zasłania horyzont, a przesunięcie ucięłoby ją w pół.
    missing *= smoothstep(0.5, 1.0, texture(
        volume[2], placeIn(ndc, pass.smoothUsed, size)).a);
    return placeIn(ndc + aside * missing * pixel, pass.smoothUsed, size);
}

void main() {
    overcast = storm.y;
    vec3 ray = cameraRay(ndc);
    vec2 place = volumePlace(ray);
    vec4 near = texture(volume[0], place);
    vec4 distant = texture(volume[1], place);
    vec3 far = distant.rgb;
    vec3 through = texture(volume[2], place).rgb;

    Pixel pixel = Pixel(vec3(0.0), vec3(0.0), NEVER);
    for (int i = 0; i < scene.bodyCount; i++)
        if (!missesBody(i, ray)) drawBody(i, ray, pixel);
    float ground = pixel.hit;
    Models models = modelsHere(ground);
    if (pixel.hit >= NEVER) {
        float skyBrightness =
            dot(pixel.sky + far + near.rgb, vec3(0.333));
        pixel.color += stars(ray) * max(1.0 - 12.0 * skyBrightness, 0.0);
    }

    // Piorun stoi pośród deszczu, więc gasi go mniej więcej połowa zasłony.
    vec3 color = near.rgb + far + pixel.color * through
        + boltLight(ray, ground) * sqrt(through);
    if (models.at < NEVER) {
        // Tuż przed tłem model przesłania to samo powietrze i dym co tło,
        // a tuż za rakietą tylko to, co jest przed nią.
        float plane = rocketPlane(ray);
        float behind = clamp(
            (models.at - plane) / max(exp2(distant.a) - plane, 1.0),
            0.0, 1.0);
        vec3 veil = near.rgb + far * behind;
        vec3 kept = mix(vec3(near.a), through, behind);
        color = color * (1.0 - models.light.a)
            + veil * models.light.a + models.light.rgb * kept;
        if (models.light.a > 0.5) pixel.hit = min(pixel.hit, models.at);
    }
    int others = int(fleet.count.x);
    int farther = int(fleet.count.y);
    color = drawFleet(
        0, farther, ray, color, near, distant, through, pixel.hit);
    if (length(ship.rocket) < ROCKET_VISIBLE) {
        float limit = pixel.hit;
        color = drawFire(ray, color, near, limit);
        vec4 plasma = marchPlasma(
            toRocket(ship.rocket), toRocket(ray), limit,
            jitter(pass.frameNumber));
        color = mix(color, color * plasma.a + plasma.rgb, near.a);
    }
    color = drawFleet(
        farther, others, ray, color, near, distant, through, pixel.hit);
    Body nearest = scene.bodies[scene.bodyCount - 1];
    vec3 drops = skyLight(nearest, dot(nearest.up, nearest.toStar)) * 1.6
        + 0.3 * flashLight(ray * 10.0);
    color = mix(color, drops, rainStreaks(ray));
    outColor = vec4(min(finite(color), vec3(30000.0)), 1.0);
}
