#version 450
#include "common.glsl"
#include "pass.glsl"

// Chmury, dym i powietrze najbliższego ciała, z przebiegu Smooth: światło
// sprzed rakiety, zza niej i to, co zostaje ze światła tła.
layout(set = 0, binding = 6) uniform sampler2D volume[3];

#include "noise.glsl"
#include "noisevolume.glsl"
#include "atmosphere.glsl"
#include "medium.glsl"
#include "clouds.glsl"
#include "lightning.glsl"
#include "shadow.glsl"
#include "cloudmarch.glsl"
#include "rain.glsl"
#include "air.glsl"
#include "rocketspace.glsl"
#include "rocket.glsl"
#include "plume.glsl"
#include "plasma.glsl"
#include "terrain.glsl"
#include "tower.glsl"
#include "ground.glsl"
#include "water.glsl"
#include "trees.glsl"
#include "groundlight.glsl"
#include "stars.glsl"

layout(location = 0) in vec2 ndc;
layout(location = 0) out vec4 outColor;

// To, co uzbierało się wzdłuż promienia od najdalszego ciała.
struct Pixel {
    vec3 color;
    vec3 sky;           // samo światło atmosfery, gasi gwiazdy tła
    float hit;          // odległość tego, co nieprzezroczyste
};

// Dalekie ciało jest małe na ekranie, więc jego powietrze i chmury liczą
// się od razu w pełnej rozdzielczości.
void addDistantAir(int index, vec3 ray, float ground, inout Pixel pixel) {
    Body body = scene.bodies[index];
    float entry, leave;
    if (body.atmosphereTop <= 0.0) return;
    if (!hitSphere(body, body.atmosphereTop, ray, entry, leave)) return;
    if (leave <= 0.0) return;
    vec3 center = body.up * (body.radius + body.altitude);
    Medium clouds = marchClouds(index, center, ray, ground, 0.0, 0.5);
    Air air = marchAir(
        index, center, ray, max(entry, 0.0), min(leave, ground),
        clouds.at, clouds.through, 0.5);
    vec3 added = air.scattered + clouds.far * air.beforeCloud;
    vec3 through = air.through * clouds.through;
    pixel.color = pixel.color * through + added;
    pixel.sky = pixel.sky * through + added + (1.0 - clouds.through);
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
}

RocketLight lightOnRocket(int index, vec3 ray, float at) {
    Body body = scene.bodies[index];
    float altitude = body.altitude;
    float sunHeight = dot(body.up, body.toStar);
    vec3 star = sunlight(body, altitude, sunHeight)
        * eclipse(index, ray * at, body.toStar)
        * cloudShadow(
            index, body.up * (body.radius + altitude), altitude, sunHeight);

    // Grunt odbija 30% światła, a z wysokości zajmuje mniej nieba.
    float seen = body.radius / (body.radius + altitude);
    vec3 ground = scene.starColor * SUN / PI * 0.3
        * max(sunHeight, 0.0) * seen * seen;
    // Bez atmosfery scaleHeight to 0, a światło gwiazd zostaje.
    float rarer = altitude / max(3.0 * body.scaleHeight, 1.0);
    vec3 sky = NIGHT_SKY + skyLight(body, sunHeight) * exp(-rarer);
    return RocketLight(
        star, toRocket(body.toStar), toRocket(body.up), sky, ground);
}

// Rakieta z płomieniem na tle behind, za bliższą częścią chmur i dymu: near
// to jej światło i przezroczystość. limit skraca się do kadłuba.
vec3 drawRocket(vec3 worldRay, vec3 behind, vec4 near, inout float limit) {
    vec3 origin = toRocket(ship.rocket);
    vec3 ray = toRocket(worldRay);
    if (ship.crashAge >= 0.0) return addExplosion(behind, origin, ray);

    RocketHit hit = marchRocket(origin, ray, scene.pixelAngle);
    if (hit.covered > 0.0 && hit.at < limit) {
        RocketLight light =
            lightOnRocket(scene.bodyCount - 1, worldRay, hit.at);
        vec3 lit = shadeRocket(origin + ray * hit.at, ray, light);
        behind = mix(behind, near.rgb + lit * near.a, hit.covered);
        if (hit.covered >= 1.0) limit = hit.at;
    }
    float shift = jitter(pass.frameNumber);
    vec3 up = toRocket(scene.bodies[scene.bodyCount - 1].up);
    vec3 fire = plumeLight(origin, ray, up, limit, shift);
    // Świecąca sadza jest gęsta, więc na tle jasnych chmur płomień zostaje
    // pomarańczowy. Czysty gaz w próżni niczego nie zasłania.
    float soot = 1.0 - exp(-0.7 * fire.r * ship.plumeBurning);
    return behind * (1.0 - soot * near.a) + near.a * fire;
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
        float reach = limit;
        color = drawRocket(ray, color, veil, reach);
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
    return placeIn(ndc + aside * missing * pixel, pass.volumeUsed, size);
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
    for (int i = 0; i < scene.bodyCount; i++) drawBody(i, ray, pixel);
    // Tuż przed gruntem wieżę przesłania to samo powietrze i dym co grunt,
    // a na tle dali i nieba tylko to, co jest przed rakietą.
    float ground = pixel.hit;
    vec4 tower = drawTower(scene.bodyCount - 1, ray, pixel.hit);
    float onGround = smoothstep(4.0, 2.0, ground / pixel.hit);
    pixel.color = mix(pixel.color, tower.rgb, tower.a * onGround);
    if (pixel.hit >= NEVER) {
        float skyBrightness =
            dot(pixel.sky + far + near.rgb, vec3(0.333));
        pixel.color += stars(ray) * max(1.0 - 12.0 * skyBrightness, 0.0);
    }

    // Piorun stoi pośród deszczu, więc gasi go mniej więcej połowa zasłony.
    vec3 color = near.rgb + far + pixel.color * through
        + boltLight(ray, ground) * sqrt(through);
    color = mix(
        color, near.rgb + tower.rgb * near.a, tower.a * (1.0 - onGround));
    int others = int(fleet.count.x);
    int farther = int(fleet.count.y);
    color = drawFleet(
        0, farther, ray, color, near, distant, through, pixel.hit);
    if (length(ship.rocket) < ROCKET_VISIBLE) {
        float limit = pixel.hit;
        color = drawRocket(ray, color, near, limit);
        color += near.a * plasmaLight(
            toRocket(ship.rocket), toRocket(ray), limit,
            jitter(pass.frameNumber));
    }
    color = drawFleet(
        farther, others, ray, color, near, distant, through, pixel.hit);
    Body nearest = scene.bodies[scene.bodyCount - 1];
    vec3 drops = skyLight(nearest, dot(nearest.up, nearest.toStar)) * 1.6
        + 0.3 * flashLight(ray * 10.0);
    color = mix(color, drops, rainStreaks(ray));
    outColor = vec4(min(color, vec3(30000.0)), 1.0);
}
