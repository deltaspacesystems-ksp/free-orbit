// Punkt gruntu widziany w tym pikselu.
struct Ground {
    vec3 fromCamera;    // m
    vec3 up;            // od środka ciała
    vec3 normal;        // z nachyleniem terenu
    vec3 local;         // miejsce w układzie ciała, m
    vec3 detail;        // to samo, ale dokładnie i modulo DETAIL_PERIOD
    float altitude;     // m
    float pixel;        // rozmiar piksela na gruncie, m
};

// Szum gruntu powtarza się co 8 najdłuższych fal, czyli czasem co kilkaset
// metrów. Po takim zagięciu miejsca sąsiednie powtórzenia nie pasują do
// siebie, a całość wciąż wraca po DETAIL_PERIOD.
vec3 unrepeated(vec3 place) {
    const float turn = 2.0 * PI / DETAIL_PERIOD;
    return place
        + 130.0 * sin(place.yzx * turn * 7.0)
        + 45.0 * sin(place.zxy * turn * 19.0);
}

// Miejsce względem środka platformy startowej: na wschód i na północ, m.
vec2 fromPad(Body body, Ground ground) {
    vec3 off = ground.fromCamera - body.pad;
    vec3 east = normalize(cross(body.pole, ground.up));
    bool hasPad = body.kind == WITH_LAUNCH_PAD && dot(off, off) < 1e12;
    return hasPad
        ? vec2(dot(off, east), dot(off, cross(ground.up, east)))
        : vec2(1e6);
}

// Czy na tej kratce kosmodromu coś stoi, 0 albo 1.
float builtCell(ivec2 cell) {
    if (min(cell.x, cell.y) < 0 || max(cell.x, cell.y) > 63) return 0.0;
    int number = 2 * cell.y + cell.x / 32;
    return float(
        scene.builtUp[number / 4][number % 4] >> uint(cell.x % 32) & 1u);
}

// To samo z łagodnymi przejściami; place jak z fromPad.
float builtAt(vec2 place) {
    // Plan sam mówi, gdzie rosną drzewa, a kratki są na niego za grube.
    float charted = planned(place);
    if (charted > 0.0)
        return charted * (1.0 - smoothstep(0.55, 0.7, planAt(place, 1.0).a));
    if (max(abs(place.x), abs(place.y)) >= scene.builtHalf) return 0.0;
    vec2 at = (place / scene.builtHalf * 0.5 + 0.5) * 64.0 - 0.5;
    ivec2 cell = ivec2(floor(at));
    vec2 part = fract(at);
    return mix(
        mix(builtCell(cell), builtCell(cell + ivec2(1, 0)), part.x),
        mix(builtCell(cell + ivec2(0, 1)), builtCell(cell + 1), part.x),
        part.y);
}

// Skoszona trawa między budynkami zamiast koloru z satelity.
vec3 lawn(vec3 color, vec2 place, float detail) {
    float green = smoothstep(0.85, 1.1, color.g / max(color.r, 1e-3));
    vec3 grass = mix(
        vec3(0.060, 0.082, 0.030), vec3(0.135, 0.130, 0.062),
        smoothstep(-0.12, 0.25, detail));
    return mix(color, grass, 0.8 * green * builtAt(place));
}

// Kolor gruntu (rgb) i ile w nim lądu (a, 0 = woda), z prawdziwej mapy.
vec4 mappedColor(Body body, Ground ground, float detail, float toPad) {
    float texel =
        texelSize(body, textureSize(colorMaps[body.map], 0).x);
    // Mapa jest zbyt gruba, żeby oglądać ją z bliska, więc brzegi plam
    // układają się wzdłuż szumu, jak prawdziwe brzegi.
    float close = body.ground == GAS
        ? 0.0 : 1.0 - smoothstep(0.5, 2.0, ground.pixel / texel);
    vec3 q = ground.local;
    if (close > 0.0) {
        vec3 far = ground.detail;
        vec3 bent = vec3(
            fractalNoise(far, 3000.0, 6, ground.pixel),
            fractalNoise(far.yzx + 911.0, 3000.0, 6, ground.pixel),
            fractalNoise(far.zxy + 377.0, 3000.0, 6, ground.pixel));
        q += bent * texel * 1.1 * close;
    }
    vec3 color = body.mapTint * textureLod(
        colorMaps[body.map], q,
        max(log2(ground.pixel / texel), 0.0)).rgb;
    if (body.ground != LIVING) {
        // Kompresja mapy barwi ciemne miejsca na zielono i fioletowo, więc
        // odcień pochodzi z większej okolicy, a z bliska zostaje jasność.
        const vec3 weights = vec3(0.30, 0.59, 0.11);
        vec3 around = body.mapTint * textureLod(
            colorMaps[body.map], q,
            max(log2(ground.pixel / texel), 0.0) + 4.0).rgb;
        vec3 tint = around / max(dot(around, weights), 1e-3);
        // Ciała naprawdę barwne, jak Mars czy Io, zostają takie, jakie są.
        float least = min(tint.r, min(tint.g, tint.b));
        float most = max(tint.r, max(tint.g, tint.b));
        float vivid = body.atmosphereTop > 0.0
            ? 1.0 : smoothstep(0.3, 0.7, most - least);
        // Dla mapy lowland to średnia barwa całego ciała.
        vec3 usual = body.lowland / max(dot(body.lowland, weights), 1e-3);
        vec3 gray = mix(usual, tint, 0.5) * dot(color, weights);
        return vec4(
            mix(gray, color, vivid), 1.0);
    }

    float blue = (color.b - color.r) / max(color.b + color.r, 1e-3);
    float bright = dot(color, vec3(0.333));
    float land = 1.0 - smoothstep(0.28, 0.42, blue)
        * (1.0 - smoothstep(0.12, 0.25, bright));

    // Mapa nie zna przylądków węższych niż kilometr, a kosmodromy stoją na
    // takich, więc wokół platformy ląd jest zawsze.
    float cape = 1.0 - smoothstep(-200.0, 200.0, toPad - 6e3 - 9e3 * detail);
    // Zarośla na piasku.
    vec3 scrub = mix(
        vec3(0.030, 0.042, 0.016), vec3(0.125, 0.115, 0.066),
        smoothstep(-0.02, 0.30, detail));
    // Mapa z satelity robi z ciemnego lasu morską zieleń. Z bliska rośliny
    // odbijają mniej niebieskiego niż zielonego.
    vec3 leafy = vec3(color.rg, min(color.b, 0.62 * color.g));
    color = mix(color, leafy, close * smoothstep(0.6, 1.0, land));
    return vec4(mix(color, scrub, cape * (1.0 - land)), max(land, cape));
}

// To samo dla wymyślonego ciała: kontynenty z szumu.
vec4 inventedColor(Body body, Ground ground, float detail, float toPad) {
    vec3 p = ground.local;
    vec3 seed = vec3(body.seed * 1.37e6);
    // Pod platformą zawsze jest ląd.
    float land = body.landBias
        + fractalNoise(p + seed, body.radius * 0.44, 9, ground.pixel)
        + 0.3 * exp(-toPad * toPad / 2.5e9);
    float region =
        fractalNoise(p + seed, body.radius * 0.11, 5, ground.pixel);
    vec3 soil = mix(
        body.lowland, body.highland,
        smoothstep(-0.12, 0.16, region + detail * 0.3));
    float iceEdge = abs(p.z) / body.radius - body.iceFrom
        + region * 0.15 + detail * 0.05;
    soil = mix(soil, body.ice, smoothstep(-0.03, 0.03, iceEdge));

    vec3 water = mix(
        body.shallowWater, body.deepWater, smoothstep(0.0, -0.05, land));
    float isLand = smoothstep(-0.003, 0.003, land);
    return vec4(mix(water, soil, isLand), isLand);
}

// Nachylenie z rzeźbą widoczną w tym pikselu. bright to rozjaśnienie koloru
// przez świeże kratery i ściemnienie w dolinach.
vec3 carvedNormal(Body body, Ground ground, float pixel, out float bright) {
    bright = 1.0;
    if (body.craters + body.hills <= 0.0 || body.ground == GAS)
        return ground.normal;
    vec3 q = normalize(ground.local);
    float wild = wildnessAt(body, q);
    float level = mapHeight(body, q, pixel);
    // Równiarki zostawiły wokół platformy tylko najdrobniejsze nierówności.
    Carved flattened = Carved(0.0, vec3(0.0), 0.0);
    if (wild < 1.0)
        flattened = reliefAt(
            body, q, ground.detail, level, pixel, RAISED - 1, CARVED_ALL);
    Carved carved = flattened;
    if (wild > 0.0)
        carved = reliefAt(
            body, q, ground.detail, level, pixel, 0, CARVED_ALL);
    bright = max(
        1.0 + 0.45 * mix(0.6 * flattened.bright, carved.bright, wild), 0.4);
    vec3 slope = fromBody(
        body, mix(0.5 * flattened.slope, carved.slope, wild));
    slope -= ground.up * dot(slope, ground.up);
    return normalize(mix(ground.up, ground.normal, wild) - slope);
}

// Jak pył bez powietrza odbija światło, względem matowej farby: tarcza
// w pełni jest równie jasna w środku i na brzegu, a naprzeciw gwiazdy
// ziarna zasłaniają własne cienie i grunt nagle jaśnieje. up bez nachylenia
// drobnych zboczy, bo zgasiłoby ich cienie.
float dustShine(vec3 up, vec3 ray, vec3 toStar) {
    float lit = max(dot(up, toStar), 0.0);
    float seen = max(-dot(up, ray), 0.0);
    float phase = acos(clamp(-dot(ray, toStar), -1.0, 1.0));
    return mix(1.0, 2.0 / max(lit + seen, 0.12), 0.75)
        * (0.62 + 0.38 * exp(-phase / 0.9) + 0.45 * exp(-phase / 0.09));
}

// Jak gęste są zarośla, 0..1; place modulo DETAIL_PERIOD.
float thicketAt(vec3 place, float pixel) {
    place = unrepeated(place);
    float bushes = fractalNoise(place.zxy + 53.0, 60.0, 6, pixel);
    float groves = fractalNoise(place.yzx + 177.0, 600.0, 3, pixel);
    return smoothstep(-0.02, 0.10, bushes + 0.9 * groves);
}

// Ile światła zostawiają gruntowi zarośla. Z daleka zlewają się w średnią,
// więc kolor z mapy się nie zmienia.
float thickets(Ground ground, float land) {
    if (land <= 0.0 || ground.pixel > 16.0) return 1.0;
    float covered = thicketAt(ground.detail, ground.pixel);
    float seen = 1.0 - smoothstep(1.0, 16.0, ground.pixel);
    return mix(1.0, mix(1.32, 0.55, covered), seen * land);
}

// Ląd, piasek i płycizna. Wyznaczamy je przed mieszaniem map, bo różnica
// zasięgu lądu na dwóch mapach nie oznacza plaży.
vec3 coastAt(float land) {
    float beach = land < 1.0 ? smoothstep(0.5, 0.75, land) : 0.0;
    return vec3(smoothstep(0.55, 0.75, land), beach,
        land < 1.0 ? land : 0.0);
}

vec4 plannedColor(
    vec4 color, Ground ground, vec2 place, float detail, inout vec3 coast
) {
    float part = planned(place)
        * (1.0 - smoothstep(60.0, 300.0, ground.pixel));
    if (part <= 0.0) return color;
    // Punkt planu ma 25 m, więc brzegi z bliska układają się wzdłuż szumu.
    vec4 plan = planAt(place, ground.pixel);
    float shore = clamp(2.0 * plan.a, 0.0, 1.0);
    float close = 1.0 - smoothstep(5.0, 30.0, ground.pixel);
    shore = mix(shore, smoothstep(
        0.40, 0.62, shore + 0.5 * detail), close);
    // Wygaszamy też piasek i płyciznę z mapy świata tam, gdzie jej
    // brzeg przebiega przez środek laguny na dokładniejszym planie.
    coast.yz *= 1.0 - smoothstep(0.0, 0.5, part);
    coast = mix(coast, coastAt(shore), part);
    return mix(color, vec4(plan.rgb, shore), part);
}

vec4 groundColor(Body body, Ground ground, vec2 place, out vec3 coast) {
    coast = vec3(1.0, 0.0, 0.0);
    if (body.ground == GAS && body.map >= 0)
        return vec4(
            mappedColor(body, ground, 0.0, 0.0).rgb
                * smoothstep(0.0, 0.1, gasFar(body)), 1.0);
    float detail = fractalNoise(ground.detail, 3000.0, 9, ground.pixel);
    float toPad = length(place);
    vec4 color = body.map >= 0
        ? mappedColor(body, ground, detail, toPad)
        : inventedColor(body, ground, detail, toPad);
    coast = coastAt(color.a);
    color = plannedColor(color, ground, place, detail, coast);
    // Pył Księżyca wymieszały uderzenia, więc jest równiejszy niż ziemia.
    float patchy = body.ground == LIVING || body.map < 0 ? 2.0 : 0.9;
    color.rgb *= 1.0 + patchy * detail * color.a;
    if (body.ground == LIVING)
        color.rgb = planned(place) > 0.0
            ? color.rgb * thickets(
                ground, color.a * (1.0 - builtAt(place)))
            : lawn(
                color.rgb * thickets(ground, color.a), place, detail);
    return color;
}

Ground groundAt(Body body, vec3 ray, float at) {
    Ground ground;
    vec3 p = body.up * (body.radius + body.altitude) + ray * at;
    ground.fromCamera = ray * at;
    ground.up = normalize(p);
    ground.local = toBody(body, p);
    Spot spot = spotUnder(body, ground.fromCamera);
    ground.detail = spot.at;
    float grazing = max(-dot(ray, ground.up), 0.03);
    // Pod małym kątem piksel jest długi, ale wciąż wąski: średnia obu.
    ground.pixel = max(at * scene.pixelAngle / sqrt(grazing), 0.01);
    ground.normal = ground.up;
    ground.altitude = 0.0;
    if (body.map >= 0 && body.groundRange > 0.0) {
        vec3 q = normalize(ground.local);
        ground.normal =
            fromBody(body, groundNormal(body, q, ground.pixel));
    }
    ground.altitude = max(groundHeight(body, spot, ground.pixel), 0.0);
    return ground;
}

// Światło od gruntu odległego o at wzdłuż promienia.
