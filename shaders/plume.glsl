// Płomienie silników. Wymiary strumienia liczy z ciśnień Plume.cs, a tu gaz
// świeci i zasłania. Każda dysza ma swój strumień; dalej zlewają się w jeden.
// Wszystko w układzie rakiety: gaz leci w stronę -Y, aż uderzy w grunt
// i rozleje się po nim na boki.

const int FIRE_STEPS = 36;
const int WALL_STEPS = 16;
const int VACUUM_STEPS = 14;        // w próżni gaz jest gładki
const float WALL_SPREAD = 0.11;     // jak szybko grubieje strumień na gruncie

const int KEROSENE = 0;
const int HYDROGEN = 1;
const int SOLID = 2;
const int HYPERGOLIC = 3;
const int ION = 4;

// Ile żaru niesie sadza albo pył i jak bardzo zasłania, według paliwa.
const float SOOT[5] = float[](1.6, 0.03, 3.0, 0.02, 0.0);

// Światło samego gazu tuż za dyszą.
const vec3 GAS_LIGHT[5] = vec3[](
    vec3(1.6, 0.75, 0.38), vec3(0.75, 0.95, 2.4), vec3(6.0, 3.6, 1.7),
    vec3(1.1, 0.62, 0.42), vec3(0.8, 2.6, 6.0));

// W próżni zostaje blade, chłodne światło wzbudzonej pary i CO.
const vec3 THIN_LIGHT = vec3(0.75, 0.85, 1.25);

// Diamenty: ten sam gaz, tylko gorętszy.
const vec3 SHOCK_LIGHT[5] = vec3[](
    vec3(26.0, 15.0, 7.5), vec3(12.0, 13.0, 21.0), vec3(26.0, 17.0, 10.0),
    vec3(18.0, 11.0, 9.0), vec3(0.0));

// Dopalanie na brzegu, gdzie gaz miesza się z tlenem.
const vec3 EDGE_LIGHT[5] = vec3[](
    vec3(9.0, 2.5, 0.35), vec3(2.2, 0.8, 0.40), vec3(14.0, 5.5, 1.3),
    vec3(1.4, 0.55, 0.22), vec3(0.0));

Flow flow;

// Gaz w jednym punkcie strumienia.
struct Gas {
    float way;          // m przebyte od dyszy
    float across;       // 0 na osi, 1 na brzegu
    float dense;        // gęstość, 1 u wylotu dyszy
    float knot;         // 0..1, jak blisko osi którejś dyszy
    vec3 swirl;         // miejsce we wzorze zawirowań, płynącym z gazem
};

// Grunt pod dyszą, w układzie rakiety.
struct Wall {
    vec3 up;
    float height;       // m od dyszy pionowo do gruntu
    float way;          // to samo wzdłuż osi
    vec3 center;        // miejsce uderzenia
    float radius;       // promień strumienia tuż nad gruntem
    vec3 along;         // dokąd spycha gaz przechylenie rakiety
};

// Strumień jednej dyszy rozpręża się do ciśnienia otoczenia, pulsuje
// w rytmie fal uderzeniowych i rozszerza, mieszając się z powietrzem.
float jetRadius(float way) {
    float settled = 1.0 - exp(-2.5 * way / flow.cell);
    float wave = sin(PI * way / flow.cell);
    float swell = 0.10 * flow.shock * wave * wave
        * exp(-0.25 * way / flow.cell);
    return mix(flow.exit, flow.radius, settled) * (1.0 + swell)
        + max(way, 0.0) * flow.spread;
}

// Promień wszystkich strumieni razem.
float fireRadius(float way) { return flow.widest + jetRadius(way); }

// Droga gazu od początku gry, m. Prawdziwy leci 3 km/s i zlałby się w oku
// w jednolitą smugę, więc ten jest wolniejszy.
float gasFlow() { return scene.clock * (55.0 + 45.0 * flow.together); }

// Kolor rozżarzonej sadzy: 1 to 2300 K, 0 to gasnące 1300 K.
vec3 sootLight(float heat) {
    vec3 cool = vec3(1.1, 0.12, 0.008);
    vec3 warm = vec3(8.0, 1.9, 0.16);
    vec3 hot = vec3(24.0, 11.5, 3.0);
    return heat < 0.5
        ? mix(cool, warm, heat * 2.0)
        : mix(warm, hot, heat * 2.0 - 1.0);
}

// Diamenty uderzeniowe: gaz ściśnięty na osi rozbłyska i gaśnie z prądem,
// więc każdy jest kroplą zwężającą się w dół, a nie krążkiem. Mieszanie
// z powietrzem rozmywa i gasi kolejne, dlatego widać tylko kilka.
float shockLight(float way, float across) {
    float cell = way / flow.cell;
    float worn = 1.0 + 0.30 * cell;
    float light = 0.0;
    // Rozmyte sąsiednie diamenty zachodzą na siebie.
    // Licznik jest całkowity, bo przy ogromnym cell dodanie 1 do ułamka nic
    // nie zmienia i pętla wieszałaby kartę.
    for (int k = -1; k <= 1; k++) {
        float i = floor(cell) + float(k);
        if (i < 0.0) continue;
        float along = cell - i - 0.75;
        float glow = along / ((along < 0.0 ? 0.13 : 0.34) * worn);
        float side = across / mix(0.42, 0.20, clamp(along + 0.3, 0.0, 1.0));
        light += exp(-glow * glow - side * side) * exp(-0.55 * i) / worn;
    }
    return flow.shock * light;
}

// Odległość od strumieni w promieniach jednego. Pola wszystkich dysz sumują
// się, więc sąsiednie zlewają się dokładnie tam, gdzie się zetkną.
float acrossJets(vec2 p, float radius, out float knot) {
    const float reach = 2.6;        // promienie w kwadracie, dalej nic
    float sum = 0.0, nearest = 1e9;
    int count = int(flow.nozzles);
    for (int i = 0; i < count; i++) {
        vec4 pair = flow.pairs[i / 2];
        vec2 from = p - (i % 2 == 0 ? pair.xy : pair.zw);
        float far = dot(from, from) / (radius * radius);
        float field = max(1.0 - far / reach, 0.0);
        nearest = min(nearest, far);
        sum += field * field;
    }
    knot = exp(-nearest * 2.0);
    if (sum <= 0.0) return 9.0;
    return sqrt(reach * (1.0 - sqrt(min(sum, 1.0))));
}

// Zawirowania rozciągnięte wzdłuż lotu gazu: duże jęzory i cienkie włókna.
// Robi je mieszanie z powietrzem; w próżni ich nie ma.
vec4 gasSwirl(vec3 place) {
    // Na 30 km jest tak rzadko, że strumień rozchodzi się już gładko.
    float mixing = smoothstep(0.02, 0.25, flow.burning);
    if (mixing <= 0.0) return vec4(0.5);
    vec3 q = place / flow.together + flow.seed * vec3(0.37, 0.0, 0.61);
    return mix(vec4(0.5), vec4(
        textureLod(noiseVolume, q / 11.0, 0.0).rg,
        textureLod(noiseVolume, q / 3.1 + 0.31, 0.0).rg), mixing);
}

// Światło z metra gazu i jego krycie na metr. shocked to siła fal
// uderzeniowych, a heated dodatkowe ciepło z wyhamowania o grunt.
vec4 gasLight(Gas gas, float shocked, float heated) {
    int kind = int(flow.kind);
    float age = gas.way / flow.reach;
    vec4 swirl = gasSwirl(gas.swirl);
    // Brzeg najpierw jest gładki, a dalej rwą go coraz większe jęzory.
    float torn = (swirl.g - 0.5) * 2.6 * smoothstep(0.03, 0.55, age)
        + (swirl.a - 0.5) * 1.3 * smoothstep(0.0, 0.12, age);
    float across = max(gas.across + torn, 0.0);
    float fill = 1.0 - smoothstep(0.62, 1.0, across);
    float ending = 1.0 - smoothstep(0.42, 1.0, age + 0.5 * (swirl.r - 0.5));
    float strands = smoothstep(0.22, 0.78, swirl.b);

    // Tuż za dyszą osłona z chłodnych spalin zasłania ogień; dalej sadza
    // dopala się i żar jest największy.
    float lit = smoothstep(0.2, 3.0, gas.way / flow.exit);
    float heat = 1.0 - 0.50 * across * across - 0.75 * age
        + 0.9 * (strands - 0.55) * smoothstep(0.0, 0.12, age)
        - 0.38 * (1.0 - lit) * float(kind == KEROSENE) + heated;
    float dense = mix(gas.dense, sqrt(gas.dense), flow.burning);
    // Bez powietrza sadza się nie dopala i gaz jest prawie przezroczysty.
    float soot = SOOT[kind] * mix(0.02, 1.0, flow.burning)
        * dense * fill * ending
        * mix(0.55, 1.5, strands) * mix(0.6, 1.0, lit);
    float cover = 1.15 * soot / flow.together;
    vec3 light = sootLight(clamp(heat, 0.0, 1.0)) * cover;

    // Cienki pas na brzegu, gdzie paliwo dostaje tlen.
    float edge = (across - 0.80) / 0.17;
    light += EDGE_LIGHT[kind] * exp(-edge * edge) * dense * ending
        * flow.burning * (0.15 + 1.1 * strands)
        * smoothstep(0.0, 0.10, age) * 0.5 / flow.together;

    // Sam gaz; bez sadzy to jedyne światło, a w próżni gaśnie do mgiełki.
    float smoothEdge = exp(-gas.across * gas.across * 2.2);
    vec3 own = kind == ION
        ? GAS_LIGHT[kind]
        : mix(THIN_LIGHT, GAS_LIGHT[kind], 0.25 + 0.75 * flow.burning);
    // Rdzeń jest gorętszy i dłużej się trzyma, włókna widać i w nim.
    float core = 1.6 * exp(-gas.across * gas.across * 7.0)
        * mix(0.6, 1.4, strands) * flow.burning;
    light += own * (smoothEdge + core) * gas.dense * (0.25 + gas.knot)
        * mix(0.35, 1.0, flow.burning)
        * (1.0 - smoothstep(0.2, 1.0, age)) / flow.together;
    if (shocked > 0.0)
        light += SHOCK_LIGHT[kind] * mix(0.7, 1.3, strands)
            * shocked * shockLight(gas.way, gas.across)
            * min(gas.dense, 1.0) / flow.together;
    return vec4(light, cover);
}

// Kierunek ciągu w układzie rakiety; Packed w Flames.cs.
vec3 thrustAxis() {
    vec2 whole = vec2(floor(flow.swivel / 4096.0), mod(flow.swivel, 4096.0));
    vec2 swivel = whole / 4096.0 - 0.5;
    return normalize(vec3(swivel.x, 1.0, swivel.y));
}

// Najkrótszy obrót, który stawia kierunek axis pionowo.
vec3 alongJet(vec3 axis, vec3 v) {
    vec3 around = vec3(-axis.z, 0.0, axis.x);
    return v + cross(around, v)
        + cross(around, cross(around, v)) / (1.0 + axis.y);
}

// up to góra w układzie płomienia, a height wysokość dyszy nad gruntem.
Wall wallBelow(vec3 up, float height) {
    float sinking = max(up.y, 0.02);
    float way = height / sinking;
    return Wall(
        up, height, way, vec3(0.0, -way, 0.0), fireRadius(way),
        vec3(0.0, -1.0, 0.0) + up * up.y);
}

// Strumień od dyszy do gruntu; nad samym gruntem skręca i zanika.
vec4 freeJet(vec3 p, Wall wall) {
    float way = -p.y;
    // Wewnątrz dzwonu gaz zwęża się ku gardzieli.
    float radius = way < 0.0
        ? flow.exit * (1.0 + 0.45 * way / flow.exit)
        : jetRadius(way);
    float height = wall.height + dot(p, wall.up);
    if (height < 0.0 || radius <= 0.0) return vec4(0.0);
    float knot;
    float across = acrossJets(p.xz, radius, knot);
    if (across > 1.6) return vec4(0.0);
    float dilution = flow.exit / radius;
    float straight = smoothstep(0.0, 0.9, height / wall.radius);
    float heated = 0.35 * exp(-height / wall.radius);
    Gas gas = Gas(
        max(way, 0.0), across, dilution * dilution, knot,
        vec3(p.x, (p.y + gasFlow()) * 0.27, p.z));
    return gasLight(gas, straight, heated) * mix(0.35, 1.0, straight);
}

// Strumień płynący po gruncie: grubieje i rzednie z odległością od miejsca
// uderzenia, a tuż nad nim jest najgorętszy, bo gaz tam wyhamował.
vec4 wallJet(vec3 p, Wall wall) {
    float height = wall.height + dot(p, wall.up);
    vec3 aside = p - wall.center - wall.up * height;
    float reach = length(aside);
    vec3 direction = aside / max(reach, 1e-3);
    // Przy przechylonej rakiecie w jedną stronę gaz leci dalej.
    float pushed = max(1.0 + 1.3 * dot(direction, wall.along), 0.25);
    float way = wall.way + 1.6 * reach / pushed;
    float thickness = 0.30 * wall.radius + WALL_SPREAD * reach;
    float across = height / thickness;
    if (height < 0.0 || across > 1.6) return vec4(0.0);

    float dilution = flow.together / wall.radius;
    float spread = min(
        wall.radius * wall.radius
            / (2.0 * max(reach, 0.5 * wall.radius) * thickness), 1.0);
    float near = reach / wall.radius;
    float heated = 0.35 * exp(-near * near * 0.5);
    Gas gas = Gas(
        way, across, dilution * dilution * spread * pushed, 0.0,
        vec3(0.0, height, (reach - gasFlow()) * 0.27)
            + direction * 5.0 * flow.together);
    return gasLight(gas, 0.0, heated);
}

// Dokłada metry gazu za to, co już jest na promieniu.
void addGas(inout vec4 sum, vec4 gas, float stride) {
    float through = exp(-gas.a * stride);
    // Gdy gaz kryje, świeci tylko to, co widać przez bliższą warstwę.
    float seen = gas.a * stride > 1e-3
        ? (1.0 - through) / gas.a : stride;
    sum.rgb += sum.a * gas.rgb * seen;
    sum.a *= through;
}

void marchFree(
    vec3 origin, vec3 ray, Wall wall, float limit, float shift,
    inout vec4 sum
) {
    const vec3 axis = vec3(0.0, 1.0, 0.0);
    float end = min(flow.reach * 1.2, wall.way + wall.radius);
    vec2 span = cylinderSpan(
        origin, ray, vec3(0.0), axis,
        -end, 0.8 * flow.exit, flow.widest + jetRadius(end) * 1.4);
    span.y = min(span.y, limit);
    if (span.y <= span.x) return;
    int steps = flow.burning <= 0.0 ? VACUUM_STEPS : FIRE_STEPS;
    // Najwięcej dzieje się przy osi, więc tam próbki są najgęstsze.
    float nearest = clamp(
        -dot(origin.xz, ray.xz) / (dot(ray.xz, ray.xz) + 1e-7),
        span.x, span.y);
    // Równe kąty widziane z odległości promienia strumienia: przy wąskiej
    // dyszy próbki leżą gęsto, a w szerokim ogonie rzadko.
    float core = fireRadius(max(-(origin.y + ray.y * nearest), 0.0));
    float first = atan((span.x - nearest) / core);
    float turn = (atan((span.y - nearest) / core) - first) / steps;
    for (int i = 0; i < steps && sum.a > 0.02; i++) {
        float side = tan(first + (float(i) + shift) * turn);
        float stride = core * (1.0 + side * side) * turn;
        addGas(
            sum, freeJet(origin + ray * (nearest + core * side), wall),
            stride);
    }
}

void marchWall(
    vec3 origin, vec3 ray, Wall wall, float limit, float shift,
    inout vec4 sum
) {
    if (wall.way >= flow.reach) return;
    float reach = (flow.reach - wall.way) * 0.75
        * (1.0 + length(wall.along));
    float thickest = 0.30 * wall.radius + WALL_SPREAD * reach;
    vec2 span = cylinderSpan(
        origin, ray, wall.center, wall.up, 0.0, thickest * 1.3, reach);
    span.y = min(span.y, limit);
    float stride = max(span.y - span.x, 0.0) / WALL_STEPS;
    for (int i = 0; i < WALL_STEPS && stride > 0.0 && sum.a > 0.02; i++) {
        float at = span.x + (float(i) + shift) * stride;
        addGas(sum, wallJet(origin + ray * at, wall), stride);
    }
}

// Światło wszystkich płomieni na promieniu, najdalej do limit, i ile widać
// przez nie w a. up to góra w układzie rakiety, a shift przesunięcie próbek
// 0..1.
vec4 plumeLight(vec3 origin, vec3 ray, vec3 up, float limit, float shift) {
    vec4 sum = vec4(0.0, 0.0, 0.0, 1.0);
    if (ship.flame <= 0.0) return sum;
    int first = int(ship.firstFlow);
    for (int i = first; i < first + int(ship.flowCount); i++) {
        flow = fleet.flows[i];
        // Zdławiony silnik ma krótszy i rzadszy płomień.
        flow.reach *= mix(0.35, 1.0, ship.flame);
        vec3 axis = thrustAxis();
        Wall wall = wallBelow(
            alongJet(axis, up),
            max(ship.plumeHeight + dot(flow.place, up), 0.0));
        vec3 from = alongJet(axis, origin - flow.place);
        vec3 along = alongJet(axis, ray);
        marchFree(from, along, wall, limit, shift, sum);
        marchWall(from, along, wall, limit, shift, sum);
    }
    return vec4(
        sum.rgb * mix(0.3, 1.0, ship.flame) * flicker(), sum.a);
}
