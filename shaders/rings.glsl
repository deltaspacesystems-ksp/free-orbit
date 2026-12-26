// Pierścienie widziane z daleka i pył wokół kamery.

// Barwa pyłu o grubości optycznej depth, widzianego w całości na skos
// o sinusie steep. inside > 0, gdy kamera jest w środku: wtedy strony jasna
// i ciemna przechodzą w siebie płynnie.
vec3 dustLight(Body body, vec3 ray, float depth, float steep, float inside) {
    float star = dot(body.toStar, body.pole);
    // Od strony gwiazdy lód świeci, a z drugiej widać to, co się przebije.
    float facing = -dot(ray, body.pole) * sign(star);
    float edge = 0.7 * inside + 1e-4;
    float bright = smoothstep(-edge, edge, facing);
    float through = exp(-depth / max(abs(star), 0.05));
    float covered = 1.0 - exp(-depth / steep);
    // Bardzo gęsty pył też trochę prześwituje: światło odbija się w nim
    // wiele razy.
    float shine = mix(
        (0.6 * through + 0.03) * covered, 0.25 * (1.0 - through), bright);
    vec3 ice = mix(
        vec3(0.62, 0.56, 0.48), vec3(0.93, 0.84, 0.70),
        smoothstep(0.1, 1.0, depth));
    // Rzadsze prążki są ciemniejsze, także tam, gdzie nic nie prześwituje.
    ice *= mix(0.35, 1.0, smoothstep(0.5, 2.6, depth));
    return ice * scene.starColor * SUN / PI * shine;
}

// Rozkład pyłu w poprzek pierścienia; w sumie po całej grubości 1.
float dustAt(Body body, float above) {
    float off = 2.0 * above / body.ringThickness;
    return max(1.0 - off * off, 0.0) * 1.5 / body.ringThickness;
}

// Jaka część pyłu zasłania widok do odległości end. Blisko kamery pył jest
// rzadszy, bo jego miejsce zajmują osobne skały.
float dustInside(Body body, float depth, float lean, float end) {
    const int STEPS = 20;
    float side = 0.5 * body.ringThickness;
    float above = body.ringSpot.z;
    float inverse = 1.0 / (abs(lean) < 1e-6 ? 1e-6 : lean);
    float first = (-side - above) * inverse;
    float second = (side - above) * inverse;
    float from = max(min(first, second), 0.0);
    end = min(end, max(first, second));
    if (end <= from) return 0.0;
    float sum = 0.0;
    float start = from;
    for (int i = 1; i <= STEPS; i++) {
        // Coraz dłuższe kroki, bo w poziomie pył ciągnie się tysiące km.
        float part = float(i) / STEPS;
        float next = from + (end - from) * part * part * part;
        float at = 0.5 * (start + next);
        sum += dustAt(body, above + lean * at) * (next - start)
            * mix(DUST_NEAR, 1.0, smoothstep(0.0, ROCKS_REACH, at));
        start = next;
    }
    return 1.0 - exp(-depth * sum);
}

// Pył na tle tego, co już narysowane; ground to odległość tła.
void drawDust(Body body, vec3 ray, float ground, inout Pixel pixel) {
    vec3 center = body.up * (body.radius + body.altitude);
    float lean = dot(ray, body.pole);
    float steep = max(abs(lean), 0.02);
    float side = 0.5 * body.ringThickness;
    bool close = abs(body.ringSpot.z) < 100.0 * body.ringThickness;
    float inside = dustAt(body, body.ringSpot.z) * side / 0.75;

    float place;
    float at = hitRings(body, center, ray, place);
    // W środku liczy się pył wokół kamery, a nie daleki punkt przecięcia.
    if (abs(body.ringSpot.z) < side) at = clamp(at, 0.0, side / steep);
    if (at < 0.0 || (at >= ground && inside <= 0.0)) return;
    vec3 p = center + ray * at;
    float broad = body.ringOuter - body.ringInner;
    place = (length(p - body.pole * dot(p, body.pole)) - body.ringInner)
        / broad;
    float depth = ringDepth(place, at * scene.pixelAngle / (steep * broad));
    // Cieńszego nie widać, a dzielenie przez covered dałoby 0/0.
    if (depth <= 1e-5) return;

    float whole = max(1.0 - exp(-depth / steep), 1e-6);
    float covered =
        close ? dustInside(body, depth, lean, ground) : whole;
    vec3 light = dustLight(body, ray, depth, steep, inside)
        * bodyShadow(body, p) * covered / whole;
    pixel.color = pixel.color * (1.0 - covered) + light;
    pixel.sky = pixel.sky * (1.0 - covered) + light;
}

// Pierścienie na tle tego, co już narysowane; ground to odległość ciała.
void drawRings(Body body, vec3 ray, float ground, inout Pixel pixel) {
    if (body.ringOuter <= 0.0) return;
    float rock = drawRingRocks(body, ray, ground, pixel);
    drawDust(body, ray, min(rock, ground), pixel);
}
