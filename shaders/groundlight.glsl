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

// Blask silników wszystkich rakiet na gruncie w punkcie spot względem
// kamery.
vec3 lightFromShips(vec3 spot) {
    vec3 glow = engineLight(toRocket(ship.rocket + spot));
    for (int i = 0; i < int(fleet.count.x); i++) {
        ship = fleet.ships[i];
        glow += engineLight(toRocket(ship.rocket + spot));
    }
    if (fleet.count.x > 0.0) ship = ownShip();
    return glow;
}

// Las rośnie tam, gdzie mapa jest zielona; z daleka zostaje sam kolor.
float woodland(Body body, Ground ground, vec4 surface, vec2 place) {
    if (body.ground != LIVING || ground.pixel >= 2.6) return 0.0;
    float green = smoothstep(0.98, 1.22, surface.g / max(surface.r, 1e-3));
    float charted = planned(place);
    if (charted > 0.0) green = mix(green, 1.0, charted) - builtAt(place);
    return 0.85 * green
        * smoothstep(0.90, 1.0, surface.a)
        * smoothstep(0.75, 0.90, dot(ground.normal, ground.up))
        * (1.0 - smoothstep(1.3, 2.6, ground.pixel));
}

vec3 shadeGround(int index, vec3 ray, float at) {
    Body body = scene.bodies[index];
    Ground ground = groundAt(body, ray, at);
    vec2 place = fromPad(body, ground);
    vec3 coast;
    vec4 surface = groundColor(body, ground, place, coast);
    // Drzewa stoją na gładszym zboczu niż to, które widać z bliska.
    float bright = 1.0;
    vec3 plain = body.ground == LIVING
        ? carvedNormal(body, ground, max(ground.pixel, 6.0), bright)
        : ground.normal;
    ground.normal = carvedNormal(body, ground, ground.pixel, bright);
    surface.rgb *= bright;

    float sunHeight = dot(ground.up, body.toStar);
    vec3 arriving = sunlight(body, ground.altitude, sunHeight)
        * eclipse(index, ray * at, body.toStar)
        * ringShadow(body, ground.up)
        * cloudShadow(
            index, ground.up * (body.radius + ground.altitude),
            ground.altitude, sunHeight);
    arriving *= terrainShadow(body, ground.fromCamera, ground.pixel, sunHeight);
    vec3 open = arriving;
    vec3 fromEngines = lightFromShips(ray * at);
    if (index == scene.bodyCount - 1) {
        // Grunt nie rzuca cienia na mapę modeli. Przy kamieniach
        // odsuń próbkę minimalnie, żeby cień dotykał podstawy.
        vec3 bias = ground.up;
        if (body.ground == LUNAR)
            bias *= mix(0.08, 1.0, smoothstep(20.0, 100.0, at));
        arriving *= modelLight(ray * at, bias, body.toStar);
    }
    vec3 skyAbove = skyLight(body, sunHeight) + flashLight(ray * at);

    vec3 water = vec3(0.0);
    if (coast.x < 1.0)
        water = seaLight(
            body, ground, ray, surface.rgb, coast.z, arriving,
            index == scene.bodyCount - 1);
    // Mokry piasek między wodą a lądem.
    float beach = body.map >= 0 ? coast.y : 0.0;
    vec3 color = mix(surface.rgb, vec3(0.34, 0.28, 0.19), 0.7 * beach);

    float wet = storm.x * (1.0 - smoothstep(3e3, 15e3, at));
    color *= 1.0 - 0.45 * wet;

    Ground flatter = ground;
    flatter.normal = plain;
    Forest forest = forestAt(
        body, flatter, place,
        scene.trees > 0.0 ? woodland(body, ground, surface, place) : 0.0);
    float shaded = treeShadow(forest);
    float reflection = body.ground == LUNAR
        ? lunarLight(
            ground.normal, ray, body.toStar, ground.pixel, sunHeight)
        : max(dot(ground.normal, body.toStar), 0.0)
            * (body.atmosphereTop > 0.0
                ? 1.0 : dustShine(ground.up, ray, body.toStar));
    vec3 direct = color / PI * SUN * arriving
        * (1.0 - 0.85 * shaded) * reflection;
    vec3 engine = color / PI * fromEngines;
    vec3 land = direct + color * skyAbove * (1.0 - 0.4 * shaded) + engine;
    if (wet > 0.0) {
        // Kałuże w zagłębieniach.
        float hollow = fractalNoise(ground.detail, 12.0, 6, ground.pixel);
        float flooded = 0.35 * wet * smoothstep(0.05, 0.14, hollow);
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
    return mix(water, land, coast.x)
        + cityLights(body, ground, sunHeight);
}
