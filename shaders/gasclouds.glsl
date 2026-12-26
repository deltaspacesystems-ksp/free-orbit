// Chmury planet gazowych i pełne pokrywy, jak na Wenus. Gazowe nie mają
// podstawy ani gruntu pod sobą: im głębiej, tym gęściej i ciemniej. Kolor
// i wysokość biorą się z mapy planety: jasne strefy to wysokie chmury,
// a w ciemnych pasach widać głębsze piętro.

const int GAS_STEPS = 150;
const int GAS_LIGHT_STEPS = 6;
const float GAS_MURK = 0.35;        // gęstość mroku pod chmurami

// O ile szybciej niż zieleń ciemnieją w głębi pozostałe barwy: chmury
// Jowisza i Saturna brązowieją, a Urana i Neptuna sinieją.
vec3 deeperHue(vec3 color) {
    float most = max(color.r, max(color.g, color.b));
    float warm = clamp(6.0 * (color.r - color.b) / max(most, 1e-3), -1.0, 1.0);
    return 1.0 + warm * vec3(-0.25, 0.08, 0.25);
}

GasPlace gasPlace(Body body, vec3 q, float pixel, float shift) {
    GasPlace place;
    if (body.ground != GAS) {
        // W świetle widzialnym pokrywa jest prawie gładka.
        float faint = fractalNoise(
            q * vec3(1.0, 1.0, 2.5), 0.6 * body.radius, 6, pixel);
        place.color = body.deckColor * (1.0 + 0.3 * faint);
        place.high = 0.5;
        return place;
    }
    int size = textureSize(colorMaps[body.map], 0).x;
    float texel = texelSize(body, size);
    // Mapa jest gruba, więc granice pasów zwijają się w wiry z szumu,
    // rozciągnięte wzdłuż równoleżników.
    vec3 wide = q * vec3(1.0, 1.0, 2.2);
    vec3 swirl = vec3(
        fractalNoise(wide, 5.0 * texel, 6, pixel),
        fractalNoise(wide.yzx + 3.1e6, 5.0 * texel, 6, pixel),
        fractalNoise(wide.zxy + 7.7e6, 5.0 * texel, 6, pixel));
    vec3 at = q + 2.2 * texel * swirl;
    float level = levelFor(body, size, pixel);
    vec3 color =
        body.mapTint * textureLod(colorMaps[body.map], at, level).rgb;
    vec3 around =
        body.mapTint * textureLod(colorMaps[body.map], at, level + 4.0).rgb;
    const vec3 weights = vec3(0.30, 0.59, 0.11);
    float bright = dot(color, weights) / max(dot(around, weights), 1e-3);
    place.color = color;
    place.high = clamp(0.5 + 1.8 * (bright - 1.0), 0.0, 1.0);

    float thick = body.cloudTop - body.cloudBottom;
    addFlow(body, q, shift, place);
    vec3 moving = withFlow(place, q) + body.weatherAge * 0.02 * thick;
    // Ta sama smuga daje kolor i wysokość, jak na zdjęciach z Juno.
    float streak = gasStreaks(moving, thick, place.wild, pixel);
    float strength = body.gasContrast;
    place.color *= exp(1.2 * strength * streak * deeperHue(place.color));
    place.at = q;
    place.roof = 0.30 + 0.30 * place.high + place.raised
        + 0.9 * strength * streak;
    // Nachylenie wierzchu, żeby pochylone zbocza rzucały cień.
    float reach = max(0.12 * thick, 4.0 * pixel);
    vec3 up = normalize(q);
    vec3 east = normalize(cross(vec3(0.0, 0.0, -1.0), up) + 1e-5);
    vec3 north = cross(up, east);
    place.slope = 0.9 * strength / reach * (
        east * (gasStreaks(
            moving + withFlow(place, q + east * reach) - withFlow(place, q),
            thick, place.wild, pixel) - streak)
        + north * (gasStreaks(
            moving + withFlow(place, q + north * reach) - withFlow(place, q),
            thick, place.wild, pixel) - streak));
    // Kłęby wyrastają tylko miejscami.
    float piled = fractalNoise(
        moving * vec3(1.0, 1.0, 2.0) + 4.4e6, 16.0 * thick, 4, pixel);
    place.lumpy = place.thunder > 0.0
        ? smoothstep(-0.05, 0.25, piled)
        : place.wild * smoothstep(0.08, 0.30, piled);
    return place;
}

float gasThick(Body body) { return body.cloudTop - body.cloudBottom; }

// Wysokość w warstwie: 0 to mrok, 1 najwyższe szczyty.
float gasLevel(Body body, vec3 p) {
    return (length(p) - body.radius - body.cloudBottom) / gasThick(body);
}

// Gęstość 0..1. Szczegóły drobniejsze niż piksel (m) wygasają.
float gasDensity(
    Body body, vec3 p, GasPlace place, float pixel, bool detailed
) {
    float level = gasLevel(body, p);
    if (level >= 1.0) return 0.0;
    bool bottomless = body.ground == GAS;
    float murk =
        bottomless ? GAS_MURK * smoothstep(0.22, 0.0, level) : 0.0;
    if (level <= 0.0) return murk;

    float thick = gasThick(body);
    // Kształty zmieniają się powoli, jak pogoda na Ziemi.
    float aging = body.weatherAge * 0.02 * thick;
    if (!bottomless) {
        vec3 q = toBody(body, p) + aging;
        float waves = fractalNoise(TURNED * q, 3.1 * thick, 6, pixel);
        return smoothstep(0.0, 0.08, level)
            * smoothstep(0.0, 0.14, 0.92 + 0.35 * waves - level);
    }
    // Wielkie wiry i smugi wzdłuż równoleżników, a w nich mniejsze kłęby.
    vec3 here = toBody(body, p);
    float climb = dot(place.slope, here - place.at);
    float roof = place.roof + 0.25 * climb / (0.25 + abs(climb));
    if (roof - level < -0.45) return murk;
    // Kłęby odnawiają się, zanim wir zdąży je rozciągnąć.
    vec3 q = turnedEast(here, place.drift) + aging;
    // Z bliska widać kłęby tam, gdzie z orbity są tylko smugi.
    float close = smoothstep(0.004, 0.0008, pixel / thick);
    float lumpy = mix(place.lumpy, 1.0, 0.7 * close);
    float heaps = lumpy <= 0.0 ? 0.0 : faded(
        cloudNoise(TILTED * q / (2.7 * thick)).g, PUFF_MEAN,
        0.5 * thick, pixel) - PUFF_MEAN;
    roof += 0.55 * lumpy * heaps;
    float inside = roof - level;
    if (inside < -0.2) return murk;

    inside += (0.10 + 0.28 * lumpy) * fractalNoise(
        TILTED * q, 0.37 * thick, detailed ? 6 : 3, pixel);
    inside += (0.04 + 0.20 * lumpy) * (faded(
        cloudNoise(TURNED * q / (0.55 * thick)).g, PUFF_MEAN,
        0.1 * thick, pixel) - PUFF_MEAN);
    if (detailed && pixel < 0.002 * thick)
        inside += 0.10 * fractalNoise(q, 0.03 * thick, 6, pixel);
    float filled = clamp(inside / 0.25, 0.0, 1.0);
    return max(murk, filled * sqrt(filled));
}

// Grubość optyczna między punktem a gwiazdą.
float gasAlongLight(
    Body body, vec3 p, GasPlace place, float pixel, float shift
) {
    float reach = 0.018;
    float sum = 0.0;
    for (int i = 0; i < GAS_LIGHT_STEPS; i++) {
        vec3 probe = p + body.toStar
            * reach * gasThick(body) * (0.6 + 0.8 * shift);
        sum += gasDensity(body, probe, place, pixel, false) * reach;
        reach *= 2.0;
    }
    return sum * body.deckDepth;
}

// Światło chmury w punkcie p.
vec3 gasLight(
    Body body, vec3 p, GasPlace place, float pixel, float turn, float shift
) {
    vec3 up = normalize(p);
    float sunHeight = dot(up, body.toStar);
    float level = clamp(gasLevel(body, p), 0.0, 1.0);
    float altitude = mix(body.cloudBottom, body.cloudTop, level);
    vec3 star = SUN * ringShadow(body, up)
        * sunlight(body, max(altitude, 0.0), sunHeight);
    float depth = gasAlongLight(body, p, place, pixel, shift);
    float above = body.deckDepth * 0.1 * gasDensity(
        body, p + up * 0.1 * gasThick(body), place, pixel, false);
    // Światło odbite wiele razy nabiera barwy, więc w głębi jest nasycona.
    float most = max(place.color.r, max(place.color.g, place.color.b));
    vec3 deep = place.color * place.color / max(most, 1e-3);
    if (body.ground != GAS) {
        // Przez całą pokrywę przebija się światło błądzące między kroplami.
        float leaked = max(sunHeight, 0.0)
            * mix(DECK_LEAKS, 1.0, exp(-0.4 * depth)) / PI;
        return place.color * (star * (mediumGlow(depth, turn) + leaked)
            + skyLight(body, sunHeight) * skyThrough(above));
    }
    deep *= 0.6 * exp(1.0 - deeperHue(place.color));
    vec3 color = mix(deep, place.color, smoothstep(0.1, 0.55, level));
    // Pod chmurami panuje mrok, choć nie ma w nim żadnego brzegu.
    float sunk = exp(min(
        (length(p) - body.radius - body.cloudBottom)
            / (0.35 * gasThick(body)), 0.0));
    return color * sunk * (star * 0.85 * mediumGlow(depth, turn)
        // Światło błądzące w chmurach rozjaśnia też cienie.
        + SUN * 0.05 * clamp(sunHeight + 0.05, 0.0, 1.0)
        + skyLight(body, sunHeight) * skyThrough(above)
        + gasFlash(body, place, toBody(body, p)));
}

// Marsz przez chmury najbliższej planety gazowej; argumenty jak w
// marchClouds.
Medium marchGas(
    int index, vec3 center, vec3 ray, float limit, float split, float shift
) {
    Body body = scene.bodies[index];
    float shown = 1.0 - gasFar(body);
    float entry, leave;
    if (body.deckDepth <= 0.0 || shown <= 0.0
        || body.ground == GAS && body.map < 0
        || !hitSphere(body, body.cloudTop, ray, entry, leave)
        || leave <= 0.0) return EMPTY;
    float from = max(entry, 0.0);
    float to = min(leave, limit);
    float bottomEntry, bottomLeave;
    if (body.ground != GAS && hitSphere(
        body, body.cloudBottom, ray, bottomEntry, bottomLeave)
    ) {
        if (body.altitude < body.cloudBottom) from = max(from, bottomLeave);
        else if (bottomEntry > 0.0) to = min(to, bottomEntry);
    }
    if (to <= from) return EMPTY;

    float thick = gasThick(body);
    float finer = USUAL_STEPS / float(scene.cloudSteps);
    float longest = max((to - from) / 16.0, 0.004 * thick) * finer;
    float turn = dot(ray, body.toStar);
    float shade = eclipse(index, ray * from, body.toStar);
    Medium medium = startMarch();
    GasPlace place;
    float placeUntil = -1.0;
    float at = from + shift * min(
        max(from * 0.008, 0.004 * thick) * finer, longest);
    vec3 last = vec3(0.0);
    for (int i = 0; i < GAS_STEPS && at < to; i++) {
        float stride =
            min(max(at * 0.013, 0.004 * thick) * finer, longest);
        float pixel = cloudPixel(at);
        vec3 p = center + ray * at;
        if (at > placeUntil) {
            place = gasPlace(body, toBody(body, p), pixel, shift);
            placeUntil = at + (0.4 + shift)
                * min(0.25 * thick, max(0.08 * at, 0.02 * thick));
        }
        float density = gasDensity(body, p, place, pixel, true);
        if (density <= 0.0) {
            at += (body.ground == GAS ? 2.5 : 1.5) * stride;
            continue;
        }
        float taken = density * body.deckDepth / thick * stride;
        vec3 light =
            shade * gasLight(body, p, place, pixel, turn, shift);
        last = light;
        add(medium, light, exp(-taken / (1.0 + 0.4 * taken)), at, split);
        if (medium.through < OPAQUE) break;
        at += stride;
    }
    // Gdy zabrakło kroków, dalej jest ta sama chmura, a nie dziura.
    if (at < to && medium.through >= OPAQUE && limit < NEVER)
        add(medium, last, 0.0, at, split);
    medium = endMarch(medium);
    // Wysoko nad planetą płynnie zastępuje je sama mapa.
    medium.near *= shown;
    medium.far *= shown;
    medium.through = mix(1.0, medium.through, shown);
    medium.nearThrough = mix(1.0, medium.nearThrough, shown);
    return medium;
}
