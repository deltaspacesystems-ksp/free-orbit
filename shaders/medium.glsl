// Chmura albo dym wzdłuż promienia. Światło jest rozdzielone na to sprzed
// rakiety i zza niej, bo rakietę rysuje osobny przebieg.
struct Medium {
    vec3 near;
    float nearThrough;  // ile światła przechodzi przez część bliższą
    vec3 far;
    float through;      // ile przechodzi przez całość
    float at;           // średnia odległość, m
};

const Medium EMPTY = Medium(vec3(0.0), 1.0, vec3(0.0), 1.0, NEVER);

// Dokłada kolejną, dalszą porcję. Do końca marszu at to suma ważona.
void add(
    inout Medium medium, vec3 light, float passing, float at, float split
) {
    float taken = medium.through * (1.0 - passing);
    if (at < split) {
        medium.near += light * taken;
        medium.nearThrough *= passing;
    } else {
        medium.far += light * taken;
    }
    medium.at += at * taken;
    medium.through *= passing;
}

Medium startMarch() {
    Medium medium = EMPTY;
    medium.at = 0.0;
    return medium;
}

// Marsz urywa się, gdy prawie nic już nie przechodzi. Ta resztka znika,
// żeby przez grubą chmurę nie prześwitywała tarcza gwiazdy.
const float OPAQUE = 0.012;

Medium endMarch(Medium medium) {
    float taken = 1.0 - medium.through;
    medium.through = max(medium.through - OPAQUE, 0.0) / (1.0 - OPAQUE);
    medium.at = taken > 1e-4 ? medium.at / taken : NEVER;
    return medium;
}

Medium behind(Medium front, Medium back) {
    float frontTaken = 1.0 - front.through;
    float backTaken = front.through * (1.0 - back.through);
    float taken = frontTaken + backTaken;
    float at = NEVER;
    if (taken > 1e-4)
        at = (frontTaken > 0.0 ? front.at * frontTaken : 0.0) / taken
            + (backTaken > 0.0 ? back.at * backTaken : 0.0) / taken;
    return Medium(
        front.near + back.near * front.nearThrough,
        front.nearThrough * back.nearThrough,
        front.far * back.nearThrough + back.far * front.through,
        front.through * back.through,
        at);
}

Medium combine(Medium a, Medium b) {
    return a.at < b.at ? behind(a, b) : behind(b, a);
}

// Rozpraszanie Mie na kropelkach wody o średnicy 12 µm: przybliżenie
// Jendersiego i d'Eona (2023, doi 10.1145/3587421.3595409), suma krzywej
// Henyeya-Greensteina i Drainego. Liczby niżej to ich wzory dla d = 12.
const float MIE_NARROW = 0.99046;       // skupienie ostrego błysku w przód
const float MIE_WIDE = 0.56687;         // i szerokiej reszty
const float MIE_ALPHA = 23.377;
const float MIE_WIDE_PART = 0.48742;
const float BRIGHTEST_MIE = 5.0;        // wyżej i tak jest już biało

float mieGlow(float turn) {
    float wide = henyey(MIE_WIDE, turn) * (1.0 + MIE_ALPHA * turn * turn)
        / (1.0 + MIE_ALPHA * (1.0 + 2.0 * MIE_WIDE * MIE_WIDE) / 3.0);
    float glow = mix(henyey(MIE_NARROW, turn), wide, MIE_WIDE_PART);
    return glow / (1.0 + glow / BRIGHTEST_MIE);
}

// Światło gwiazdy rozproszone w stronę kamery. Pierwsze odbicie to Mie,
// a kolejne rzędy są słabsze, ale wchodzą głębiej i są mniej kierunkowe.
// depth to grubość optyczna w stronę gwiazdy.
float mediumGlow(float depth, float turn) {
    const int orders = 4;
    float again = 0.0;
    float part = 0.55;
    for (int i = 1; i < orders; i++) {
        float phase = mix(
            henyey(-0.2 * part, turn), henyey(0.76 * part, turn), 0.65);
        again += part * exp(-depth * part) * phase;
        part *= 0.52;
    }
    // Tuż pod brzegiem jest za mało kropel, żeby odesłać światło z powrotem,
    // więc krawędzie kłębów są ciemniejsze niż ich środek.
    float edge = 1.0 - 0.4 * exp(-1.5 * depth);
    again *= mix(edge, 1.0, clamp(0.5 + 0.7 * turn, 0.0, 1.0));
    return exp(-depth) * mieGlow(turn) + again * 4.4;
}

// Barwa wymieszana w chmurze: jej cienie są szare, a nie niebieskie
// od nieba ani brązowe od niskiego słońca. part 1 to zupełna szarość.
vec3 grayed(vec3 light, float part) {
    return mix(light, vec3(dot(light, vec3(0.3, 0.5, 0.2))), part);
}

// Ile rozproszonego światła nieba dochodzi przez grubość optyczną depth.
// Maleje wolniej niż wykładniczo, bo światło błądzi w chmurze.
float skyThrough(float depth) {
    return 0.55 * exp(-0.5 * depth) + 0.45 * exp(-0.12 * depth);
}

// Przesunięcie próbek inne w każdym pikselu i klatce, żeby zamiast warstw
// był szum, który znika po uśrednieniu. Między pikselami losowe, bo każdy
// regularny wzór zgrywa się z sampleOffset i zostawia kręgi albo kreski.
// Złoty podział rozkłada kolejne klatki równo.
float jitter(int frame) {
    uvec2 pixel = uvec2(gl_FragCoord.xy);
    uint mixed = (pixel.x * 1597334677u) ^ (pixel.y * 3812015801u);
    mixed = (mixed ^ (mixed >> 15)) * 2246822519u;
    mixed ^= mixed >> 13;
    // Każde 3 x 3 piksele dzielą krok po równo między siebie, więc średnia
    // z sąsiadów w smooth.frag prawie nie ma ziarna.
    uint part = (pixel.x % 3u) * 3u + (pixel.y % 3u) * 7u;
    float still =
        (float(part % 9u) + float(mixed >> 8) / 16777216.0) / 9.0;
    return fract(still + 0.61803399 * float(frame % 1024));
}
