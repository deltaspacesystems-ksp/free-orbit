// Morze: fale głębokiej wody, odbicie nieba, słońce na falach i piana
// u brzegu.

const int SEA_WAVES = 14;
const float LONGEST_WAVE = 90.0;    // m; każda kolejna fala jest krótsza
const float SHORTER = 0.72;
const float WAVE_SLOPE = 0.060;     // nachylenie jednej fali przy bryzie

const float BRIGHTEST_SPARKLE = 7.0;

struct Sea {
    vec3 normal;        // w świecie
    float rough;        // wariancja nachylenia fal drobniejszych niż piksel
    float gust;         // siła wiatru w tym miejscu, około 1
};

// Suma fal sinusoidalnych w różne strony. Każda mieści się w DETAIL_PERIOD
// całkowitą liczbę razy, więc na jego granicy nie widać szwu.
Sea seaAt(Body body, Ground ground, vec3 ray) {
    vec3 q = ground.detail;
    // O widoczności fal decyduje dłuższy bok rzutu piksela na wodę.
    float pixel = ground.pixel / sqrt(max(-dot(ray, ground.up), 0.03));
    vec3 wind = unrepeated(q);
    float gust = 1.0 + 1.6 * fractalNoise(wind, 1500.0, 3, pixel);
    // Same najdłuższe sinusoidy dałyby równoległe pasy w odblasku.
    float pattern = 1.0 - smoothstep(0.5, 2.5, pixel);
    // Po zaniknięciu grzbietów widać jeszcze kępy drobnych fal.
    if (pixel < 30.0 && pattern < 1.0)
        gust += 0.9 * (1.0 - pattern) * fractalNoise(wind, 60.0, 3, pixel);
    float steep = WAVE_SLOPE * gust;
    float lost = 0.5 * float(SEA_WAVES);
    if (pattern <= 0.0)
        return Sea(ground.up, lost * steep * steep + 0.0012, gust);
    // Bez tego zagięcia fale układałyby się w regularną kratę.
    vec3 bend = textureLod(noiseVolume, q / 480.0, 0.0).rgb - 0.5;
    q += bend * 26.0;

    vec3 slope = vec3(0.0);
    float size = LONGEST_WAVE;
    for (int i = 0; i < SEA_WAVES; i++) {
        float seen = pattern * smoothstep(6.25, 12.5, size / pixel);
        if (seen <= 0.0) break;
        float turn = float(i) * 2.399963;
        float z = 1.0 - (2.0 * float(i) + 1.0) / float(SEA_WAVES);
        vec3 way = vec3(sqrt(1.0 - z * z) * vec2(cos(turn), sin(turn)), z);
        vec3 k = round(way * DETAIL_PERIOD / size)
            * (2.0 * PI / DETAIL_PERIOD);
        float phase = dot(k, q) + scene.clock * sqrt(9.81 * length(k));
        slope += normalize(k) * (cos(phase) * seen);
        lost -= 0.5 * seen * seen;
        size *= SHORTER;
    }
    slope = fromBody(body, slope * steep);
    slope -= ground.up * dot(slope, ground.up);
    return Sea(
        normalize(ground.up - slope), lost * steep * steep + 0.0012, gust);
}

// Jeden prześwietlony brzeg chmury robiłby z odbicia ziarno.
const float BRIGHTEST_MIRROR = 4.0;
const int MIRROR_ROWS = 7;
const int MIRROR_COLUMNS = 3;
const float SIDE_BLUR = 0.8;        // względem rozmycia w pionie

// Niebo w kierunku ray: to, co widać na ekranie, a poza nim przybliżenie.
// Fale rozciągają odbicie w pionie o spread, w radianach.
vec3 mirroredSky(
    Body body, vec3 up, vec3 ray, float sunHeight, float spread
) {
    float height = max(dot(ray, up), 0.0);
    vec3 sky = skyLight(body, sunHeight)
        * mix(1.9, 0.75, sqrt(height));
    float depth = dot(ray, cross(scene.up, scene.right));
    vec2 place = vec2(
        dot(ray, scene.right) / scene.tanX,
        dot(ray, scene.up) / scene.tanY) / max(depth, 1e-3);
    float inside = 1.0 - max(abs(place.x), abs(place.y));
    if (depth <= 0.0 || inside <= 0.0) return sky;
    vec2 size = vec2(textureSize(volume[1], 0));
    vec2 along = vec2(
        dot(up, scene.right) / scene.tanX, dot(up, scene.up) / scene.tanY)
        * spread;
    vec3 shown = vec3(0.0);
    for (int i = 0; i < MIRROR_ROWS * MIRROR_COLUMNS; i++) {
        // Na boki też, bo inaczej brzegi chmur odbijają się w ostre pasy.
        float part = (float(i / MIRROR_COLUMNS) + 0.5)
            / float(MIRROR_ROWS);
        float column = (float(i % MIRROR_COLUMNS) + 0.5)
            / float(MIRROR_COLUMNS);
        vec2 aside = vec2(along.y, -along.x) * (column - 0.5) * SIDE_BLUR;
        vec2 at = place + along * part + aside;
        float seen = smoothstep(
            0.0, 0.25, 1.0 - max(abs(at.x), abs(at.y)));
        at = clamp(at, -1.0, 1.0);
        shown += mix(sky, min(
            textureLod(
                volume[1], placeIn(at, pass.smoothUsed, size), 0.0).rgb,
            vec3(BRIGHTEST_MIRROR)), seen);
    }
    return mix(sky, shown / float(MIRROR_ROWS * MIRROR_COLUMNS),
        smoothstep(0.0, 0.25, inside));
}

// Światło wody. color to jej barwa z mapy, shore 0 na pełnym morzu i 1 na
// brzegu, a arriving światło gwiazdy, które tu dociera.
vec3 seaLight(
    Body body, Ground ground, vec3 ray, vec3 color, float shore,
    vec3 arriving, bool nearest
) {
    Sea sea = seaAt(body, ground, ray);
    float sunHeight = dot(ground.up, body.toStar);
    float facing = max(-dot(ray, sea.normal), 0.02);
    // Szorstka woda widziana płasko odbija mniej niż gładka.
    float grazing = pow(1.0 - facing, 5.0) / (1.0 + 14.0 * sea.rough);
    float mirror = 0.02 + 0.98 * grazing;

    vec3 bounced = reflect(ray, sea.normal);
    float height = dot(bounced, ground.up);
    bounced = normalize(bounced + ground.up
        * max(0.02 + 1.5 * sqrt(sea.rough) * grazing - height, 0.0));
    vec3 sky = nearest
        ? mirroredSky(
            body, ground.up, bounced, sunHeight, 5.0 * sqrt(sea.rough))
        : skyLight(body, sunHeight);

    // Tarcza gwiazdy na tysiącach małych pochyłych luster (Beckmann).
    vec3 middle = normalize(body.toStar - ray);
    float lean = max(dot(middle, sea.normal), 0.05);
    float spread = 2.0 * sea.rough + 0.0004;
    float tilt = (1.0 - lean * lean) / (lean * lean);
    float facets = exp(-tilt / spread) / (PI * spread * pow(lean, 4.0));
    float reflecting = 0.02
        + 0.98 * pow(1.0 - max(dot(middle, body.toStar), 0.0), 5.0);
    vec3 sparkle = SUN * arriving * reflecting * facets
        / (4.0 * max(facing, 0.12)) * step(0.0, sunHeight);

    // W głębi światło błądzi i wraca w barwie wody; przy brzegu jaśniej.
    vec3 lit = SUN * arriving * max(sunHeight, 0.0) / PI
        + skyLight(body, sunHeight);
    vec3 shallow = vec3(0.045, 0.16, 0.15);
    vec3 deep = mix(color * 0.65, shallow, smoothstep(0.02, 0.55, shore));

    // Piana: fale łamiące się u brzegu i grzywacze w podmuchach.
    vec3 q = ground.detail;
    float lace = fractalNoise(
        q + vec3(scene.clock * 0.35), 15.0, 5, ground.pixel);
    float rows = sin(shore * 34.0 + scene.clock * 0.6 + lace * 9.0);
    float surf = smoothstep(0.30, 0.62, shore)
        * smoothstep(0.1, 0.9, rows * 0.5 + 0.5 + lace);
    float caps = smoothstep(0.23, 0.36, lace) * smoothstep(1.0, 1.5, sea.gust);
    float foam = clamp(0.8 * surf + 0.5 * caps, 0.0, 1.0)
        * (1.0 - smoothstep(1.0, 5.0, ground.pixel));
    deep = mix(deep, vec3(0.62), foam);
    // Odblask jaśniejszy niż klisza wytrzyma zlałby się w białą plamę.
    float glare = dot(sparkle, vec3(0.333));
    // Z bliska iskrzą osobne fale. Z orbity widać ich średnią, ogromną
    // i jasną, więc jak oko ściskamy ją potęgą: środek nie jest płaski.
    sparkle *= mix(
        1.0 / (1.0 + glare / BRIGHTEST_SPARKLE),
        0.2 * pow(max(glare, 1e-3), -0.45),
        smoothstep(3.0, 40.0, ground.pixel));
    return deep * lit * (1.0 - mirror)
        + (sky * mirror + sparkle) * (1.0 - foam);
}
