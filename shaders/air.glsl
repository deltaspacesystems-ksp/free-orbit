const int AIR_STEPS = 12;
const float RAYS_REACH = 60000.0;       // m, dalej smug cienia nie widać

// Światło powietrza wzdłuż promienia.
struct Air {
    vec3 scattered;     // dołożone przez powietrze
    vec3 through;       // ile zostaje ze światła zza powietrza
    vec3 beforeCloud;   // to samo, ale tylko do chmury
};

// Światło rozproszone więcej niż raz, z grubsza jednakowe w każdą stronę.
vec3 scatteredAgain(Body body, float altitude, float sunHeight) {
    if (body.skyKnown > 0.0) return skyTable(0, altitude, sunHeight);
    vec3 part = body.dustColor
        * (1.0 - exp(-body.scatter * body.scaleHeight * 2.0));
    float higher = altitude + body.scaleHeight * 0.7;
    return sunlight(body, higher, sunHeight + 0.05)
        * part / (1.0 - 0.6 * part) * 0.6 / (4.0 * PI);
}

// Miejsce próbki na odcinku 0..1, zagęszczone wokół dense.
float airPlace(float part, float dense) {
    float off = part - dense;
    float room = off < 0.0 ? dense : 1.0 - dense;
    return dense + off * abs(off) / max(room, 1e-4);
}

// Burza pyłowa to kłęby ciągnące się setki kilometrów, a nie równa mgła.
float dustPatch(Body body, vec3 p, float at) {
    if (body.dustStorm <= 0.0) return 1.0;
    vec3 q = toBody(body, p) + 9000.0 * body.weatherAge;
    float pixel = max(cloudPixel(at), 1.0);
    float waves = fractalNoise(TILTED * q, 1.3e6, 3, pixel)
        + 0.6 * fractalNoise(TURNED * q, 1.7e5, 3, pixel);
    return mix(1.0, clamp(1.0 + 2.6 * waves, 0.25, 2.0), body.dustStorm);
}

// Oderwana warstwa mgły: tak cienka, że widać ją tylko przy brzegu tarczy.
void addMist(
    Body body, vec3 ray, float from, float to, float shade,
    inout vec3 light, vec3 through
) {
    const float halfThick = 9000.0;     // m
    float upIn, upOut, lowIn, lowOut;
    if (body.mistDepth <= 0.0
        || !hitSphere(body, body.mistAt + halfThick, ray, upIn, upOut)) return;
    float inside = max(min(upOut, to) - max(upIn, from), 0.0);
    if (hitSphere(body, body.mistAt - halfThick, ray, lowIn, lowOut))
        inside -= max(min(lowOut, to) - max(lowIn, from), 0.0);
    float covered =
        1.0 - exp(-body.mistDepth * max(inside, 0.0) / (2.0 * halfThick));
    vec3 middle = body.up * (body.radius + body.altitude)
        + ray * 0.5 * (max(upIn, from) + min(upOut, to));
    float sunHeight = dot(normalize(middle), body.toStar);
    light += shade * covered * vec3(0.35, 0.45, 1.0) / (4.0 * PI)
        * smoothstep(-0.45, 0.1, sunHeight) * scene.starColor;
}

// Światło powietrza między odległościami from i to. To zza chmury odległej
// o cloudAt jest osłabione o cloudThrough. Chmury rzucają w nim smugi cienia.
// Losowe przesunięcie shift dotyczy tylko tego, co ma ostre brzegi: cieni,
// chmur i kłębów pyłu. Samo powietrze jest gładkie, więc szum byłby na nim
// widoczny jak tkanina na niebie.
Air marchAir(
    int index, vec3 center, vec3 ray, float from, float to,
    float cloudAt, float cloudThrough, float shift
) {
    Body body = scene.bodies[index];
    float shade = eclipse(index, ray * from, body.toStar);
    float turn = dot(ray, body.toStar);
    vec3 fromAir = airGlow(body, turn);
    float fromHaze = hazeGlow(body, turn);
    // Próbki najgęściej tam, gdzie powietrze: przy kamerze, która w nim
    // jest, a z kosmosu w najniższym punkcie promienia.
    float lowest = body.altitude < body.atmosphereTop
        ? from
        : clamp(-dot(center, ray), from, to);
    float ahead = (lowest - from) / max(to - from, 1.0);

    vec3 light = vec3(0.0);
    vec3 beforeCloud = vec3(1.0);
    vec3 depth = vec3(0.0);
    for (int i = 0; i < AIR_STEPS; i++) {
        float start = airPlace(float(i) / AIR_STEPS, ahead);
        float end = airPlace(float(i + 1) / AIR_STEPS, ahead);
        float at = from + mix(start, end, shift) * (to - from);
        vec3 edged = center + ray * at;
        vec3 p = center
            + ray * (from + 0.5 * (start + end) * (to - from));
        float toCenter = length(p);
        float altitude = toCenter - body.radius;
        float height = max(altitude, 0.0) / body.scaleHeight;
        float stride = (end - start) * (to - from);
        float amount = exp(-height) * stride * dustPatch(body, edged, at);
        float ozone = body.ozone * stride * max(
            1.0 - abs(height - OZONE_LEVEL) / OZONE_REACH, 0.0);
        float haze = hazeAt(height) * stride;
        vec3 taken =
            body.scatter * amount + body.haze * haze + OZONE * ozone;

        bool behindCloud = at >= cloudAt;
        float sunHeight = dot(p, body.toStar) / toCenter;
        vec3 star = sunlight(body, altitude, sunHeight);
        if ((at < RAYS_REACH || body.deckDepth > 0.0) && !behindCloud)
            star *= cloudShadow(
                index, edged, length(edged) - body.radius, sunHeight);
        vec3 scattered = star * (fromAir * amount + fromHaze * haze)
            + scatteredAgain(body, altitude, sunHeight)
                * (body.scatter * body.dustColor * amount
                    + body.haze * haze);
        light += (behindCloud ? cloudThrough : 1.0)
            * shade * scattered * exp(-depth)
            * (1.0 - exp(-taken)) / max(taken, 1e-6);
        depth += taken;
        if (!behindCloud) beforeCloud = exp(-depth);
    }
    addMist(body, ray, from, to, shade, light, beforeCloud);
    return Air(SUN * light, exp(-depth), beforeCloud);
}
