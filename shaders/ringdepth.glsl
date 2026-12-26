// Pierścienie w płaszczyźnie równika. Układ pasów jak u Saturna: ciemny C,
// gęsty B, przerwa Cassiniego i A z wąską przerwą Enckego.

// Grubość optyczna w miejscu place (0 = krawędź wewnętrzna, 1 = zewnętrzna).
// width to szerokość tego, co widać.
float ringDepth(float place, float width) {
    float soft = max(width, 0.002);
    // Dalej suma poniżej to samo zaokrąglenie, raz trochę ponad zero.
    if (place < -soft || place > 1.0 + soft) return 0.0;
    #define RIM(at) smoothstep(-soft, soft, place - (at))
    float depth = 0.12 * RIM(0.0) + 1.5 * RIM(0.281)
        - 1.54 * RIM(0.692) + 0.55 * RIM(0.765) - 0.63 * RIM(1.0);
    depth *= 1.0 - (RIM(0.947) - RIM(0.952)) * min(0.005 / soft, 1.0);
    // Tysiące wąskich prążków; te cieńsze niż piksel zlewają się w średnią.
    float stripes = 0.0;
    float count = 24.0;
    for (int i = 0; i < 10; i++, count *= 2.3) {
        if (2.0 * count * width >= 1.0) break;
        float at = place * count;
        float cell = floor(at);
        float part = smoothstep(0.0, 1.0, at - cell);
        stripes += (mix(
            hash(ivec3(int(cell), i, 5)), hash(ivec3(int(cell) + 1, i, 5)),
            part) - 0.5) * clamp(1.0 - 2.0 * count * width, 0.0, 1.0);
    }
    return max(depth, 0.0) * (1.0 + 0.5 * stripes);
}

// Gdzie promień z punktu from (od środka ciała) przecina pierścienie.
// Oddaje odległość, a w place miejsce między krawędziami.
float hitRings(Body body, vec3 from, vec3 ray, out float place) {
    float at = -dot(from, body.pole) / dot(ray, body.pole);
    float reach = length(from + ray * at);
    place = (reach - body.ringInner) / (body.ringOuter - body.ringInner);
    return at;
}

// Ile światła gwiazdy przepuszczają pierścienie nad punktem gruntu up.
float ringShadow(Body body, vec3 up) {
    if (body.ringOuter <= 0.0) return 1.0;
    float place;
    float at = hitRings(body, up * body.radius, body.toStar, place);
    if (at <= 0.0) return 1.0;
    return exp(-ringDepth(place, 0.003)
        / max(abs(dot(body.toStar, body.pole)), 0.05));
}
