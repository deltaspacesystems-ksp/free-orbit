// Smuga dymu za rakietą: łańcuch kapsuł o promieniach liczonych w
// SmokeTrail.cs. Tu dostają kształt kłębów i światło.

const int SMOKE_GROUPS = 16;    // jak w SmokeTrail.cs
const int GROUP_NODES = 15;
const int SMOKE_PADS = 3;
const int PAD_RINGS = 16;
const int MAX_HITS = 12;
const int SMOKE_STEPS = 44;

struct SmokeNode {
    vec3 center;        // względem kamery, m
    float radius;       // m
    float density;      // tłumienie światła, 1/m
    float linked;       // 1 = kapsuła sięga do następnego węzła
    float age;          // s
    float unused;
};

// Obłok rozlany po gruncie: pierścienie w równych odstępach od nearest do
// farthest. Każdy to połowa grubości, wysokość środka, gęstość i prędkość.
struct SmokePad {
    vec3 center;        // względem kamery, m
    float nearest;      // m od środka
    vec3 up;
    float farthest;     // ujemne = nie ma obłoku
    // Nasyp, z którego dym spływa: wysokość i promień, m.
    float deck;
    float deckRadius;
    float unused0;
    float unused1;
    vec4 trench;        // XYZ oś kanału płomieni, W jak mocno niesie dym
    vec4 rings[PAD_RINGS];
};

layout(set = 0, binding = 3, std430) readonly buffer Smoke {
    vec4 groups[SMOKE_GROUPS];      // kule wokół kolejnych węzłów
    SmokePad pads[SMOKE_PADS];
    SmokeNode nodes[];
} smoke;

// Kapsuły, przez które przechodzi promień tego piksela.
int hitNodes[MAX_HITS];
int hitCount = 0;
bool hitPads[SMOKE_PADS];

// Dym w jednym punkcie, uśredniony z kształtów, które się tam nakładają.
struct Puff {
    float gap;          // m do najbliższej kapsuły, ujemne w środku
    float inside;       // 0 na brzegu, 1 na osi
    float radius;
    float density;
    vec3 fromAxis;
    vec3 flow;          // m/s, dokąd płyną kłęby
    float old;          // 0 = świeży, 1 = rozmyty przez wiatr
    float weight;
};

vec3 alongNode(int i) {
    return smoke.nodes[i].linked > 0.0
        ? smoke.nodes[i + 1].center - smoke.nodes[i].center
        : vec3(0.0);
}

float widestAt(int i) {
    float radius = smoke.nodes[i].radius;
    return smoke.nodes[i].linked > 0.0
        ? max(radius, smoke.nodes[i + 1].radius)
        : radius;
}

// Odcinek promienia, na którym może być kapsuła, trochę z zapasem.
bool hitNode(int i, vec3 ray, out float entry, out float leave) {
    vec3 start = smoke.nodes[i].center;
    vec3 axis = alongNode(i);
    float radius = widestAt(i);
    float slope = dot(ray, axis);
    float first = dot(ray, start);
    float lengthSquared = dot(axis, axis);
    float apart = lengthSquared - slope * slope;
    float u = apart > 1e-4 * lengthSquared
        ? clamp((slope * first - dot(axis, start)) / apart, 0.0, 1.0)
        : 0.0;
    vec3 nearest = start + axis * u;
    float at = dot(ray, nearest);
    float room = radius * radius - dot(nearest, nearest) + at * at;
    entry = min(first, first + slope) - radius;
    leave = max(first, first + slope) + radius;
    if (room <= 0.0 || leave <= 0.0) return false;
    if (apart > 1e-4 * lengthSquared) {
        float reach = sqrt(room * lengthSquared / apart);
        entry = max(entry, at - reach);
        leave = min(leave, at + reach);
    }
    return true;
}

bool hitGroup(int group, vec3 ray) {
    vec4 ball = smoke.groups[group];
    float at = max(dot(ball.xyz, ray), 0.0);
    vec3 off = ball.xyz - ray * at;
    return dot(off, off) < ball.w * ball.w;
}

// Czoło obłoku wybiega w jedne strony dalej niż w inne. Zwraca, ile razy
// dalej i ile razy wyżej.
vec2 padLobe(int i, vec3 direction) {
    vec3 place = direction * 0.21 + vec3(0.37 * float(i));
    vec2 lobe = textureLod(noiseVolume, place, 0.0).rg;
    float fine = textureLod(noiseVolume, place * 3.3 + 0.5, 0.0).r;
    float along = dot(direction, smoke.pads[i].trench.xyz);
    float carried = smoke.pads[i].trench.w * (1.3 * along * along - 0.35);
    return vec2(0.62, 0.70)
        + vec2(0.45, 0.55) * lobe + vec2(0.18, 0.15) * fine
        + vec2(0.45, 0.15) * carried;
}

const float WIDEST_LOBE = 1.7;
const float TALLEST_LOBE = 1.55;

vec2 hitPad(SmokePad pad, vec3 ray) {
    if (pad.farthest < 0.0) return vec2(0.0);
    float thickest = 0.0, top = 0.0;
    for (int i = 0; i < PAD_RINGS; i += 5) {
        thickest = max(thickest, pad.rings[i].x);
        top = max(top, pad.rings[i].x + pad.rings[i].y);
    }
    return cylinderSpan(
        vec3(0.0), ray, pad.center, pad.up, -thickest - pad.deck, top * TALLEST_LOBE,
        (pad.farthest + thickest) * WIDEST_LOBE);
}

// Zbiera trafione kapsuły i obłoki i zwraca wspólny odcinek promienia.
// shortcut: najwyżej MAX_HITS kapsuł; wzdłuż osi smugi dalsze znikają, ale
// tam i tak zasłaniają je bliższe.
vec2 findSmoke(vec3 ray) {
    vec2 span = vec2(NEVER, 0.0);
    for (int group = 0; group * GROUP_NODES < scene.smokeCount; group++) {
        if (!hitGroup(group, ray)) continue;
        int first = group * GROUP_NODES;
        int last = min(first + GROUP_NODES, scene.smokeCount);
        for (int i = first; i < last && hitCount < MAX_HITS; i++) {
            float entry, leave;
            if (!hitNode(i, ray, entry, leave)) continue;
            hitNodes[hitCount++] = i;
            span = vec2(min(span.x, entry), max(span.y, leave));
        }
    }
    for (int i = 0; i < SMOKE_PADS; i++) {
        vec2 inPad = hitPad(smoke.pads[i], ray);
        hitPads[i] = inPad.y > inPad.x;
        if (hitPads[i])
            span = vec2(min(span.x, inPad.x), max(span.y, inPad.y));
    }
    return vec2(max(span.x, 0.0), span.y);
}

void addShape(
    inout Puff sum, float gap, float radius, float density,
    vec3 fromAxis, vec3 flow, float old
) {
    if (gap < sum.gap) {
        sum.gap = gap;
        if (sum.weight <= 0.0) sum.radius = radius;
    }
    if (gap >= 0.0) return;
    float inside = -gap / radius;
    float weight = inside * inside + 1e-4;
    // Pierwszy kształt zastępuje promień zapamiętany z zewnątrz.
    if (sum.weight <= 0.0) sum.radius = 0.0;
    sum.inside = max(sum.inside, inside);
    sum.radius += radius * weight;
    sum.density += density * weight;
    sum.fromAxis += fromAxis * weight;
    sum.flow += flow * weight;
    sum.old += old * weight;
    sum.weight += weight;
}

// W przekroju (odległość od środka, wysokość) obłok to łańcuch kapsuł.
void addPad(int i, vec3 p, inout Puff sum) {
    SmokePad pad = smoke.pads[i];
    vec3 from = p - pad.center;
    float height = dot(from, pad.up);
    vec3 flat0 = from - pad.up * height;
    float reach = length(flat0);
    vec3 outward = flat0 / max(reach, 1e-3);
    vec2 lobe = padLobe(i, outward);
    // Za krawędzią nasypu dym spływa i układa się na niższym gruncie.
    height += pad.deck
        * smoothstep(0.35, 1.25, reach / max(pad.deckRadius, 1.0));
    reach /= lobe.x;

    float size = max(pad.farthest - pad.nearest, 1e-3);
    float place = clamp((reach - pad.nearest) / size, 0.0, 1.0);
    float number = place * float(PAD_RINGS - 1);
    int first = min(int(number), PAD_RINGS - 2);
    vec4 ring = mix(
        pad.rings[first], pad.rings[first + 1], number - float(first));
    float radius = ring.x * lobe.y;
    vec2 off = vec2(
        reach - pad.nearest - place * size, height - ring.y * lobe.y);
    addShape(
        sum, length(off) - radius, radius, ring.z,
        outward * off.x + pad.up * off.y, outward * ring.w, 0.25);
}

Puff smokeAt(vec3 p) {
    Puff sum = Puff(NEVER, 0.0, 0.0, 0.0, vec3(0.0), vec3(0.0), 0.0, 0.0);
    for (int hit = 0; hit < hitCount; hit++) {
        int i = hitNodes[hit];
        SmokeNode node = smoke.nodes[i];
        vec3 axis = alongNode(i);
        vec3 fromStart = p - node.center;
        float u = clamp(
            dot(fromStart, axis) / max(dot(axis, axis), 1e-6), 0.0, 1.0);
        float radius = node.radius;
        float density = node.density;
        if (node.linked > 0.0) {
            radius = mix(radius, smoke.nodes[i + 1].radius, u);
            density = mix(density, smoke.nodes[i + 1].density, u);
        }
        vec3 fromAxis = fromStart - axis * u;
        addShape(
            sum, length(fromAxis) - radius, radius, density, fromAxis,
            vec3(0.0), 1.0 - exp(-node.age / 14.0));
    }
    for (int i = 0; i < SMOKE_PADS; i++)
        if (hitPads[i]) addPad(i, p, sum);
    if (sum.weight > 0.0) {
        sum.radius /= sum.weight;
        sum.density /= sum.weight;
        sum.fromAxis /= sum.weight;
        sum.flow /= sum.weight;
        sum.old /= sum.weight;
    }
    return sum;
}

// Kłęby wielkości promienia. Przejście między dwiema skalami szumu jest
// płynne, więc wzór rośnie razem ze smugą i nie przeskakuje.
float smokeLumps(vec3 p, float radius) {
    float scale = log2(max(radius, 0.25));
    float wave = exp2(floor(scale)) * 2.3;
    vec3 q = scene.smokeAnchor + p;
    // Duże wiry wykręcają mniejsze, stąd kosmyki zamiast kulek.
    vec3 bend = textureLod(noiseVolume, q / (wave * 3.7), 0.0).rgb - 0.5;
    q += bend * wave * 0.55;
    vec2 small = textureLod(noiseVolume, q / wave, 0.0).rg;
    vec2 large = textureLod(noiseVolume, q / (wave * 2.0), 0.0).rg;
    vec2 lumps = mix(small, large, fract(scale));
    vec2 fine = textureLod(noiseVolume, q / (wave * 0.31), 0.0).rg;
    float tiny = textureLod(noiseVolume, q / (wave * 0.105), 0.0).g;
    return lumps.r * 0.42 + lumps.g * 0.24
        + fine.r * 0.12 + fine.g * 0.13 + tiny * 0.09;
}

// Kłęby niesione przez płynący dym. Wzór jedzie z nim przez chwilę i wraca,
// a dwa przesunięte wzory przenikają się tak, że powrotu nie widać.
float flowingLumps(vec3 p, Puff puff) {
    const float cycle = 1.6;        // s
    const float fastest = 30.0;     // m/s, szybszy ruch rozciągałby wzór
    float speed = length(puff.flow);
    if (speed < 1.0) return smokeLumps(p, puff.radius);
    vec3 way = puff.flow * min(1.0, fastest / speed) * cycle;
    float phase = fract(scene.clock / cycle);
    return mix(
        smokeLumps(p - way * (phase - 0.5), puff.radius),
        smokeLumps(p - way * (fract(phase + 0.5) - 0.5), puff.radius),
        abs(2.0 * phase - 1.0));
}

// Wypełnienie dymem 0..1. Świeży kłąb ma wyraźny brzeg, a stary przechodzi
// w mgłę. Najgęściej jest zawsze przy osi.
float smokeFill(vec3 p, Puff puff) {
    float eaten = (1.0 - flowingLumps(p, puff))
        * mix(1.05, 0.85, puff.old) - 0.20;
    float edge = mix(0.26, 0.65, puff.old);
    return smoothstep(0.0, edge, puff.inside - eaten)
        * (0.45 + 0.55 * puff.inside);
}

// Grubość optyczna w stronę gwiazdy: cała kapsuła i najbliższy kłąb.
float smokeAlongLight(vec3 p, Puff puff, vec3 toStar) {
    float slope = dot(puff.fromAxis, toStar);
    float inner = dot(puff.fromAxis, puff.fromAxis)
        - puff.radius * puff.radius;
    float way = -slope + sqrt(max(slope * slope - inner, 0.0));
    float bump = smokeFill(p + toStar * puff.radius * 0.16, puff);
    return puff.density * (0.42 * way + 0.8 * puff.radius * bump);
}

// Dym między kamerą a rakietą rzednie, żeby start nie zniknął w bieli.
float clearView(float at) {
    float rocket = length(ship.rocket);
    return rocket > ROCKET_VISIBLE
        ? 1.0 : smoothstep(0.35, 1.0, at / rocket);
}

// Marsz przez smugę, najdalej do limit.
Medium marchSmoke(
    int index, vec3 center, vec3 ray, float limit, float split, float shift
) {
    vec2 span = findSmoke(ray);
    span.y = min(span.y, limit);
    if (span.y <= span.x) return EMPTY;

    Body body = scene.bodies[index];
    vec3 middle = center + ray * (span.x + span.y) * 0.5;
    vec3 up = normalize(middle);
    float sunHeight = dot(up, body.toStar);
    float altitude = length(middle) - body.radius;
    vec3 star = SUN
        * sunlight(body, altitude, sunHeight)
        * cloudShadow(index, middle, altitude, sunHeight)
        * eclipse(index, ray * span.x, body.toStar);
    vec3 sky = grayed(skyLight(body, sunHeight), 0.6);
    float turn = dot(ray, body.toStar);

    Medium medium = startMarch();
    float at = span.x;
    for (int i = 0; i < SMOKE_STEPS && at < span.y; i++) {
        vec3 p = ray * at;
        Puff puff = smokeAt(p);
        float stride = max(puff.radius * 0.15, at * 0.002);
        if (puff.gap >= 0.0) {
            // Bez najmniejszego kroku promień muskający brzeg kłębu zużyłby
            // wszystkie próbki, zanim doszedłby do dymu za nim.
            at += max(puff.gap, puff.radius * 0.1) * (1.0 + 0.1 * shift);
            continue;
        }
        float amount = puff.density * smokeFill(p, puff) * clearView(at);
        if (amount > 0.0) {
            float depth = smokeAlongLight(p, puff, body.toStar);
            float upward = dot(puff.fromAxis, up) / puff.radius;
            vec3 light = star * mediumGlow(depth, turn) * 0.95
                + sky * (0.55 + 0.45 * upward) * (1.1 - 0.5 * puff.inside)
                + engineLight(toRocket(ship.rocket + p)) * 0.25;
            add(medium, light, exp(-amount * stride), at, split);
            if (medium.through < OPAQUE) break;
        }
        at += stride * (i == 0 ? shift : 1.0);
    }
    return endMarch(medium);
}
