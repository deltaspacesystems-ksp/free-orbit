// Rozżarzone powietrze przy wejściu w atmosferę: oślepiająca fala uderzeniowa
// przed rakietą i gładkie zasłony światła, które spływają z jej krawędzi.
// Wszystko w układzie rakiety.

const int PLASMA_STEPS = 96;
const float WAKE_LENGTH = 9.0;          // w długościach rakiety

// Fala uderzeniowa, w promieniach kadłuba: jak daleko stoi przed czołem,
// jak szeroko się otwiera, jak szybko i ile rozchodzi się dalej na metr.
const float SHOCK_STANDOFF = 0.28;
const float SHOCK_WIDTH = 2.3;
const float SHOCK_OPENING = 1.7;
const float SHOCK_SPREAD = 0.05;

// Symulacja z WakeFlow.cs: plastry w poprzek śladu, od najmłodszego.
layout(set = 0, binding = 18) uniform sampler3D wakeFlow;
const float WAKE_SLICES = 72.0;
const float WAKE_MARGIN = 3.0;          // w połowach grubości śladu
const float WAKE_HOTTEST = 2.0;

// Miejsce w opływie wokół rakiety.
struct Stream {
    float gap;          // m do brzegu, ujemne w środku
    float width;        // m, połowa grubości śladu w tym miejscu
    float sheet;        // m, grubość świecącej zasłony na brzegu
    float behind;       // m za rakietą
    float facing;       // 1 od czoła, -1 w cieniu za kadłubem
    float shock;        // m do fali uderzeniowej, ujemne za nią
    float head;         // 1 = powietrze uderza w falę prostopadle, 0 = z boku
    float past;         // m od wierzchołka fali wzdłuż opływu
};

// Rakieta rozciągnięta wzdłuż opływu na długość wake.
Stream streamAt(vec3 p, float wake) {
    float r = ship.hullRadius;
    float size = rocketLength() - 2.0 * r;
    vec3 off = p - vec3(0.0, r, 0.0);
    float slant = scene.airFlow.y;
    float along = dot(off, scene.airFlow);
    float place = (off.y - slant * along) / max(1.0 - slant * slant, 0.03);
    place = clamp(place, 0.0, size);

    // Fala to łuk wokół kadłuba: w przekroju szerokość² = A(1 - e^-t) i dalej
    // powolne rozchodzenie. Odległość od niej przybliża gradient.
    float front = mix(
        slant < 0.0 ? size : 0.0, place,
        smoothstep(0.02, 0.12, 1.0 - slant * slant));
    vec3 beside = off - scene.airFlow * along
        - (vec3(0.0, 1.0, 0.0) - scene.airFlow * slant) * front;
    float past = along - slant * front + r * (1.0 + SHOCK_STANDOFF);
    float opened = past / (SHOCK_OPENING * r);
    float ahead = exp(-max(opened, 0.0));
    float wide = SHOCK_WIDTH * r;
    float later = SHOCK_SPREAD * max(past, 0.0);
    float square = wide * wide * (opened < 0.0 ? opened : 1.0 - ahead)
        + 2.0 * wide * later + later * later;
    float slope = wide * wide * ahead / (SHOCK_OPENING * r)
        + (past > 0.0 ? 2.0 * SHOCK_SPREAD * (wide + later) : 0.0);
    float away = dot(beside, beside);
    float steep = sqrt(4.0 * away + slope * slope);
    float shock = (away - square) / max(steep, 1e-3);

    float behind = clamp(along - slant * place, 0.0, wake);
    vec3 flowed = off - scene.airFlow * behind;
    place = clamp(flowed.y, 0.0, size);
    vec3 outward = flowed - vec3(0.0, place, 0.0);
    float far = length(outward);
    float width = r + 0.06 * behind;
    return Stream(
        far - width, width, 0.16 * r + 0.075 * behind, behind,
        -dot(outward, scene.airFlow) / max(far, 1e-3),
        shock, slope / max(steep, 1e-3), max(past, 0.0));
}

// Żar z symulacji, około 1 w smugach i 0 między nimi. x to miejsce wzdłuż
// cienia kadłuba, a y w poprzek.
float flowHeat(vec3 p, Stream stream, float wake) {
    float r = ship.hullRadius;
    float slant = scene.airFlow.y;
    float lean = sqrt(max(1.0 - slant * slant, 1e-4));
    vec3 across = lean > 0.02
        ? (vec3(0.0, 1.0, 0.0) - scene.airFlow * slant) / lean
        : vec3(1.0, 0.0, 0.0);
    vec3 off = p - vec3(0.0, rocketLength() * 0.5, 0.0);
    float straight = (rocketLength() * 0.5 - r) * lean;
    vec2 place = vec2(
        dot(off, across) / (straight + (1.0 + WAKE_MARGIN) * stream.width),
        dot(off, cross(scene.airFlow, across))
            / ((1.0 + WAKE_MARGIN) * stream.width));
    // Dwa kolejne kroki przenikają się, a oba płyną z powietrzem.
    float stride = floor(scene.wakePhase);
    float phase = scene.wakePhase - stride;
    float slice = stream.behind / wake * (WAKE_SLICES - 1.0 - stride);
    float depth = (slice + 0.5 + stride * (1.0 - phase)) / WAKE_SLICES;
    vec2 seen = textureLod(
        wakeFlow, vec3(place * 0.5 + 0.5, depth), 0.0).rg;
    return mix(seen.x, seen.y, phase) * WAKE_HOTTEST;
}

// Światło (rgb) i zasłanianie (a) na metr drogi.
vec4 plasmaAt(vec3 p, Stream stream, float wake) {
    float r = ship.hullRadius;
    float size = rocketLength();
    float torn = smoothstep(0.0, 2.5 * r, stream.behind);

    // Fala uderzeniowa: ostra z zewnątrz, a do środka gaśnie łagodnie. Im
    // bardziej prostopadle uderza w nią powietrze, tym jest gorętsza.
    float front = smoothstep(-0.2, 0.9, stream.facing) * (1.0 - torn);
    float power = stream.head * stream.head;
    float inward = max(-stream.shock, 0.0);
    float outward = max(stream.shock, 0.0) / r;
    float depth = r * 0.22 + 0.05 * stream.past;
    float edge = exp(-outward / 0.025) * exp(-inward / depth) / depth
        * exp(-stream.past / (1.1 * size));
    float shock = edge * power;
    float rim = edge * (0.10 + 0.5 * stream.head);
    float halo = exp(-outward / 0.45) * (stream.shock > 0.0 ? 1.0 : 0.0)
        * power / r;

    // Gorące powietrze spływa z krawędzi zasłoną, która rozmywa się z drogą.
    // Między zasłonami, w cieniu kadłuba, jest ciemniej.
    float side = stream.gap / stream.sheet;
    float sheet = exp(-side * side) / stream.sheet
        * exp(-stream.behind / (1.6 * size));
    float inner = smoothstep(0.0, 1.0, -stream.gap / stream.width)
        / stream.width * smoothstep(0.0, 2.0 * size, stream.behind);
    float veil = (0.95 * sheet * (0.35 + 0.65 * max(front, torn))
            + 0.55 * inner)
        * mix(1.0, 0.1 + 1.9 * flowHeat(p, stream, wake), torn)
        * exp(-stream.behind / (2.6 * size));

    vec3 copper = mix(
        vec3(1.0, 0.30, 0.07), vec3(1.0, 0.33, 0.15), scene.thinAir);
    vec3 peach = vec3(1.0, 0.50, 0.24);
    vec3 warm = mix(peach, copper, smoothstep(0.0, 1.2 * size, stream.behind));
    return vec4(
        vec3(1.0, 0.60, 0.28) * shock * 3.2 + peach * rim * 0.8
            + vec3(1.0, 0.34, 0.09) * halo * 0.35 + warm * veil,
        0.5 * shock + 0.3 * rim + 0.6 * veil);
}

// Światło plazmy na promieniu, najdalej do limit, i ile przez nią widać.
vec4 marchPlasma(vec3 origin, vec3 ray, float limit, float shift) {
    if (scene.plasma <= 0.0) return vec4(0.0, 0.0, 0.0, 1.0);
    float r = ship.hullRadius;
    float size = rocketLength();
    float wake = size * WAKE_LENGTH;
    vec3 middle = vec3(0.0, size * 0.5, 0.0);
    float along = abs(scene.airFlow.y) * size * 0.5 + 3.2 * r;
    float aside = length(vec2(
        size * 0.5 * sqrt(max(1.0 - scene.airFlow.y * scene.airFlow.y, 0.0)),
        2.5 * r)) + 0.21 * wake + SHOCK_WIDTH * r;
    vec2 span = cylinderSpan(
        origin, ray, middle, scene.airFlow, -along, wake, aside);
    span.y = min(span.y, limit);

    vec3 light = vec3(0.0);
    float through = 1.0;
    float at = span.x;
    for (int i = 0; i < PLASMA_STEPS && at < span.y; i++) {
        vec3 p = origin + ray * at;
        Stream stream = streamAt(p, wake);
        // Przed falą jest już tylko poświata.
        float reach = 1.5 * r;
        if (stream.shock > reach) {
            at += max(0.7 * (stream.shock - reach), 0.15 * r);
            continue;
        }
        // Gęsto przy fali i na zasłonie, rzadziej między nimi.
        float stride = max(
            0.05 * r + 0.006 * stream.past,
            min(max(0.40 * stream.sheet, 0.30 * abs(stream.gap)),
                0.35 * abs(stream.shock)));
        stride = min(stride, span.y - at);
        vec4 gas = scene.plasma
            * plasmaAt(p + ray * stride * (0.25 + 0.5 * shift), stream, wake);
        light += through * gas.rgb * stride;
        through *= exp(-gas.a * stride);
        at += stride;
    }
    return vec4(light, through);
}
