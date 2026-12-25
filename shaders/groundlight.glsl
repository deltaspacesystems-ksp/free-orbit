// Oświetlenie gruntu: słońce, cienie, morze, drzewa i światła miast.

// Światła miast nocą. Z bliska rozpadają się na pojedyncze ulice.
vec3 cityLights(Body body, Ground ground, float sunHeight) {
    float dark = 1.0 - smoothstep(-0.12, 0.02, sunHeight);
    if (body.hasLights <= 0.0 || dark <= 0.0) return vec3(0.0);
    int size = textureSize(lightMaps[body.map], 0).x;
    float shown = textureLod(
        lightMaps[body.map], ground.local,
        levelFor(body, size, ground.pixel)).r;
    float grains = fractalNoise(ground.detail, 1500.0, 6, ground.pixel);
    float streets = max(1.0 + 7.0 * grains, 0.0);
    return vec3(1.0, 0.62, 0.28) * shown * shown * streets * dark * 1.5;
}

// Jaką część gwiazdy zasłania rakieta; p i normal w układzie rakiety.
float rocketShadow(vec3 p, vec3 normal, vec3 toStar) {
    float size = rocketLength();
    if (ship.crashAge >= 0.0 || dot(p, p) >= 25.0 * size * size)
        return 0.0;
    return marchRocket(p + normal * 0.05, toStar, scene.starAngle).covered;
}

// Cień i blask silników wszystkich rakiet na gruncie w punkcie spot
// względem kamery.
void lightFromShips(
    vec3 spot, vec3 up, vec3 toStar, out float shadow, out vec3 glow
) {
    vec3 near = toRocket(ship.rocket + spot);
    shadow = rocketShadow(near, toRocket(up), toRocket(toStar));
    glow = engineLight(near);
    for (int i = 0; i < int(fleet.count.x); i++) {
        ship = fleet.ships[i];
        near = toRocket(ship.rocket + spot);
        shadow = max(
            shadow, rocketShadow(near, toRocket(up), toRocket(toStar)));
        glow += engineLight(near);
    }
    if (fleet.count.x > 0.0) ship = ownShip();
}

// Las rośnie tam, gdzie mapa jest zielona; z daleka zostaje sam kolor.
float woodland(Body body, Ground ground, vec4 surface) {
    if (body.atmosphereTop <= 0.0 || body.map < 0) return 0.0;
    float green = surface.g / max(surface.r, 1e-3);
    return 0.85 * smoothstep(0.98, 1.22, green)
        * smoothstep(0.90, 1.0, surface.a)
        * smoothstep(0.75, 0.90, dot(ground.normal, ground.up))
        * (1.0 - smoothstep(1.3, 2.6, ground.pixel));
}

vec3 shadeGround(int index, vec3 ray, float at) {
    Body body = scene.bodies[index];
    Ground ground = groundAt(body, ray, at);
    vec2 place = fromPad(body, ground);
    vec4 surface = groundColor(body, ground, place);
    vec3 plain = ground.normal;
    if (max(abs(place.x), abs(place.y)) > PAD_HALF)
        ground.normal = roughNormal(body, ground, surface.a);

    float sunHeight = dot(ground.up, body.toStar);
    vec3 arriving = sunlight(body, ground.altitude, sunHeight)
        * eclipse(index, ray * at, body.toStar)
        * cloudShadow(
            index, ground.up * (body.radius + ground.altitude),
            ground.altitude, sunHeight);
    vec3 open = arriving;
    float shadow;
    vec3 fromEngines;
    lightFromShips(ray * at, ground.up, body.toStar, shadow, fromEngines);
    arriving *= 1.0 - shadow;
    arriving *= 1.0 - towerShadow(body, ray * at);
    vec3 skyAbove = skyLight(body, sunHeight) + flashLight(ray * at);

    vec3 water = vec3(0.0);
    if (surface.a < 1.0)
        water = seaLight(
            body, ground, ray, surface.rgb, surface.a, arriving,
            index == scene.bodyCount - 1);
    // Mokry piasek między wodą a lądem.
    float beach = surface.a < 1.0 && body.map >= 0
        ? smoothstep(0.5, 0.75, surface.a) : 0.0;
    vec3 color = mix(surface.rgb, vec3(0.34, 0.28, 0.19), 0.7 * beach);

    float wet = storm.x * (1.0 - smoothstep(3e3, 15e3, at));
    color *= 1.0 - 0.45 * wet;

    Ground flatter = ground;
    flatter.normal = plain;
    Forest forest = forestAt(
        body, flatter, place, woodland(body, ground, surface));
    float shaded = treeShadow(forest);
    vec3 direct = color / PI * SUN * arriving * (1.0 - 0.85 * shaded)
        * max(dot(ground.normal, body.toStar), 0.0);
    vec3 engine = color / PI * fromEngines;
    vec3 land = direct + color * skyAbove * (1.0 - 0.4 * shaded) + engine;
    if (wet > 0.0) {
        // Kałuże w zagłębieniach, a na betonie cienka warstwa wody.
        float hollow = fractalNoise(ground.detail, 12.0, 6, ground.pixel);
        bool paved = max(abs(place.x), abs(place.y)) < PAD_HALF;
        float flooded = wet * (paved ? 1.0 : 0.35)
            * smoothstep(paved ? -0.2 : 0.05, 0.14, hollow);
        float facing = clamp(-dot(ray, ground.up), 0.0, 1.0);
        float mirror = 0.03 + 0.97 * pow(1.0 - facing, 5.0);
        vec3 bounced = reflect(ray, ground.up);
        land = mix(
            land,
            mirroredSky(body, ground.up, bounced, sunHeight, 0.03),
            mirror * flooded);
    }
    vec4 trees = treesBefore(
        forest, body, toBody(body, ground.up), ray, at, SUN * open / PI,
        skyAbove);
    land = land * (1.0 - trees.a) + trees.rgb;
    return mix(water, land, smoothstep(0.55, 0.75, surface.a))
        + cityLights(body, ground, sunHeight);
}
