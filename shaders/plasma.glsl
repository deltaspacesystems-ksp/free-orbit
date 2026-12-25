// Rozżarzone powietrze przy wejściu w atmosferę: fala uderzeniowa przed
// rakietą i świecący ślad za nią. Wszystko w układzie rakiety.

const int PLASMA_STEPS = 28;
const float WAKE_LENGTH = 9.0;          // w długościach rakiety

// Odległość od rakiety rozciągniętej wzdłuż opływu na długość wake: ujemna
// w środku. behind to odległość za rakietą, m.
float wakeDistance(vec3 p, float wake, out float behind) {
    float r = ship.hullRadius;
    float size = rocketLength() - 2.0 * r;
    vec3 off = p - vec3(0.0, r, 0.0);
    float slant = scene.airFlow.y;
    float along = dot(off, scene.airFlow);
    float place = (off.y - slant * along) / max(1.0 - slant * slant, 0.03);
    place = clamp(place, 0.0, size);
    behind = clamp(along - slant * place, 0.0, wake);
    vec3 flowed = off - scene.airFlow * behind;
    place = clamp(flowed.y, 0.0, size);
    // Ślad najpierw zwęża się za rakietą, a potem powoli rozszerza.
    float width = r * (1.0 - 0.35 * smoothstep(0.0, 6.0 * r, behind))
        + 0.035 * behind;
    return length(flowed - vec3(0.0, place, 0.0)) - width;
}

// Światło z metra plazmy w punkcie p.
vec3 plasmaGlow(vec3 p, float wake) {
    float r = ship.hullRadius;
    float behind;
    float gap = wakeDistance(p, wake, behind);
    float age = behind / wake;
    float layer = r * (0.22 + 0.05 * behind / r);
    if (gap > 4.0 * layer) return vec3(0.0);

    // Opływ rozciąga kłęby w długie smugi.
    vec3 flowing = p - scene.airFlow
        * (0.8 * dot(p, scene.airFlow) + scene.clock * 25.0 * r);
    float ragged = textureLod(
        noiseVolume, flowing / (r * 17.0), 0.0).g * 0.6
        + textureLod(noiseVolume, flowing / (r * 5.0), 0.0).g * 0.4;
    float torn = smoothstep(0.0, 3.0 * r, behind);
    gap += (ragged - 0.55) * 1.8 * layer * torn;

    // Przed rakietą cienka i jasna warstwa, za nią brzeg śladu, w którym
    // gaz wciąż się miesza i świeci.
    float outside = max(gap, 0.0) / layer;
    float inside = max(-gap, 0.0) / (layer * mix(1.5, 4.0, torn));
    float shell = exp(-outside * outside * 1.8 - inside * inside);
    float fading = mix(1.0, 0.16, torn) * exp(-age * 4.0)
        * smoothstep(1.0, 0.6, age);
    float streaks = mix(
        1.0, 0.1 + 2.6 * smoothstep(0.5, 0.85, ragged), torn);

    vec3 hot = mix(
        vec3(1.0, 0.42, 0.12), vec3(1.0, 0.36, 0.34), scene.thinAir);
    vec3 cool = mix(
        vec3(1.0, 0.14, 0.02), vec3(0.62, 0.12, 0.42), scene.thinAir);
    float heat = exp(-outside * 0.9) * exp(-age * 3.0);
    return mix(cool, hot, heat) * shell * fading * streaks / layer;
}

// Światło plazmy na promieniu, najdalej do limit.
vec3 plasmaLight(vec3 origin, vec3 ray, float limit, float shift) {
    if (scene.plasma <= 0.0) return vec3(0.0);
    float r = ship.hullRadius;
    float size = rocketLength();
    float wake = size * WAKE_LENGTH * clamp(scene.plasma * 2.0, 0.3, 1.0);
    vec3 middle = vec3(0.0, size * 0.5, 0.0);
    float along = abs(scene.airFlow.y) * size * 0.5 + 2.0 * r;
    float aside = length(vec2(
        size * 0.5 * sqrt(max(1.0 - scene.airFlow.y * scene.airFlow.y, 0.0)),
        2.5 * r)) + 0.05 * wake;
    vec2 span = cylinderSpan(
        origin, ray, middle, scene.airFlow, -along, wake, aside);
    span.y = min(span.y, limit);
    if (span.y <= span.x) return vec3(0.0);

    // Najgęściej tam, gdzie promień mija rakietę.
    float nearest = clamp(dot(middle - origin, ray), span.x, span.y);
    vec3 sum = vec3(0.0);
    for (int i = 0; i < PLASMA_STEPS; i++) {
        float u = (float(i) + shift) / PLASMA_STEPS * 2.0 - 1.0;
        float reach = u < 0.0 ? nearest - span.x : span.y - nearest;
        float at = nearest + sign(u) * u * u * reach;
        float stride = 4.0 * abs(u) * reach / PLASMA_STEPS;
        sum += plasmaGlow(origin + ray * at, wake) * stride;
    }
    return sum * scene.plasma * 1.5;
}
