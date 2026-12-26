// Płomień silnika. Wymiary strumienia liczy z fizyki Plume.cs, a tu jest
// świecenie gazu. Wszystko w układzie rakiety: gaz leci w stronę -Y, aż
// uderzy w grunt i rozleje się po nim na boki.

const int PLUME_STEPS = 40;
const int WALL_STEPS = 24;
const int VACUUM_STEPS = 12;        // w próżni gaz jest gładki
const float PLUME_TAIL = 3.0;       // długość całości w długościach rdzenia
const float WALL_SPREAD = 0.11;     // jak szybko grubieje strumień na gruncie

// Gaz w jednym punkcie strumienia.
struct Gas {
    float way;          // m przebyte od dyszy
    float across;       // 0 na osi, 1 na brzegu
    float dense;        // gęstość, 1 u wylotu dyszy
    vec3 swirl;         // miejsce we wzorze zawirowań, płynącym z gazem
};

// Grunt pod dyszą, w układzie rakiety.
struct Wall {
    vec3 up;
    float way;          // m od dyszy do gruntu wzdłuż osi
    vec3 center;        // miejsce uderzenia
    float radius;       // promień strumienia tuż nad gruntem
    vec3 along;         // dokąd spycha gaz przechylenie rakiety
};

// Strumień rozpręża się do ciśnienia otoczenia, pulsuje w rytmie fal
// uderzeniowych i rozszerza, mieszając się z powietrzem.
float plumeRadiusAt(float way) {
    float settled = 1.0 - exp(-2.5 * way / ship.plumeCell);
    float wave = sin(PI * way / ship.plumeCell);
    float swell = 0.12 * ship.plumeShock * wave * wave
        * exp(-0.25 * way / ship.plumeCell);
    return mix(ship.plumeExit, ship.plumeRadius, settled) * (1.0 + swell)
        + way * ship.plumeSpread;
}

// Droga gazu od początku gry, m. Prawdziwy leci 3 km/s i zlałby się w oku
// w jednolitą smugę, więc ten jest wolniejszy.
float gasFlow() { return scene.clock * 110.0 * ship.plumeExit; }

// Kolor rozżarzonej sadzy: 1 najgorętsza, 0 gasnąca.
vec3 sootColor(float heat) {
    vec3 cool = vec3(0.80, 0.09, 0.005);
    vec3 warm = vec3(1.0, 0.30, 0.035);
    vec3 hot = vec3(1.0, 0.56, 0.17);
    return heat < 0.5
        ? mix(cool, warm, heat * 2.0)
        : mix(warm, hot, heat * 2.0 - 1.0);
}

// Diamenty uderzeniowe: skośne fale zbiegają się na osi w jasny dysk Macha.
// Stoją w miejscu, choć gaz przez nie pędzi.
float shockLight(float way, float across) {
    float cell = way / ship.plumeCell;
    float phase = fract(cell);
    float line = abs(1.0 - phase / 0.82) * 0.8;
    float along = (phase - 0.82) / (phase < 0.82 ? 0.05 : 0.16);
    float side = across / 0.3;
    float knot = exp(-along * along - side * side * side * side);
    float off = (across - line) / 0.07;
    return ship.plumeShock * exp(-cell * 0.22)
        * (4.5 * knot + 0.9 * exp(-off * off));
}

// Zawirowania rozciągnięte wzdłuż lotu gazu: duże jęzory i cienkie włókna.
// Robi je mieszanie z powietrzem; w próżni ich nie ma.
vec4 gasSwirl(vec3 place) {
    if (ship.plumeBurning <= 0.0) return vec4(0.5);
    vec3 q = place / ship.plumeExit;
    return vec4(
        textureLod(noiseVolume, q / 8.0, 0.0).rg,
        textureLod(noiseVolume, q / 2.3, 0.0).rg);
}

// Światło z metra gazu, w jednostkach na promień dyszy. shocked to siła fal
// uderzeniowych, a heated dodatkowe ciepło z wyhamowania o grunt.
vec3 gasLight(Gas gas, float shocked, float heated) {
    float age = gas.way / ship.plumeCore;
    vec4 swirl = gasSwirl(gas.swirl);
    float torn = (swirl.g - 0.5) * 2.2 + (swirl.a - 0.5) * 0.9;
    float across = max(
        gas.across + torn * smoothstep(0.02, 1.1, age), 0.0);
    float cooled = max(age - heated, 0.0);
    float strands = mix(0.15, 1.9, smoothstep(0.25, 0.8, swirl.b));
    strands = mix(1.0, strands, ship.plumeBurning * smoothstep(0.0, 0.3, age));

    // Przy dyszy gaz jest prawie przezroczysty; sadza rozżarza się dalej.
    // Brzeg jest ostry, a im dalej od osi, tym gaz chłodniejszy.
    float core = (1.0 - smoothstep(0.35, 0.95, across)) * exp(-cooled * 0.7)
        * mix(0.16, 1.0, smoothstep(0.0, 0.4, age));
    float heat = 1.05 - cooled * 0.40 - 0.60 * across * across
        + 0.9 * (swirl.b - 0.5);
    vec3 light = sootColor(clamp(heat, 0.0, 1.0)) * core * strands * 1.0;
    if (shocked > 0.0)
        light += vec3(1.0, 0.84, 0.62) * shocked
            * shockLight(gas.way, gas.across) * 1.1;

    // Na brzegu sadza dopala się w tlenie z powietrza.
    float edge = (across - 0.78) / 0.30;
    float burning = ship.plumeBurning * exp(-edge * edge)
        * smoothstep(0.02, 0.35, age) * strands * (0.3 + 1.2 * swirl.r);
    light +=
        sootColor(clamp(0.52 - cooled * 0.18, 0.0, 1.0)) * burning * 1.5;

    // Sam gaz świeci słabo na niebiesko; widać to dopiero w próżni.
    light += vec3(0.16, 0.24, 0.5) * exp(-across * across * 1.6)
        * (1.0 - ship.plumeBurning) * 4.0;
    return light * gas.dense * smoothstep(PLUME_TAIL, 0.4, age);
}

Wall wallBelow(vec3 up) {
    float sinking = max(up.y, 0.02);
    float way = max(ship.plumeHeight, 0.0) / sinking;
    return Wall(
        up, way, vec3(0.0, -way, 0.0), plumeRadiusAt(way),
        vec3(0.0, -1.0, 0.0) + up * up.y);
}

// Wiązka z rocket.glsl w promieniach wspólnego wylotu: dysza na środku
// i cztery wokół.
const float CLUSTER_NOZZLE = 0.4;
const float CLUSTER_ASIDE = 0.6;

// Osobny strumień z każdej dyszy wiązki, zanim się zleją. To ten sam
// strumień, tylko mniejszy, więc ma też gęstsze diamenty.
vec3 clusterJets(vec3 p, float way, float shocked, float heated) {
    float small = way / CLUSTER_NOZZLE;
    float radius = plumeRadiusAt(small) * CLUSTER_NOZZLE;
    float outer = length(abs(p.xz) - CLUSTER_ASIDE * ship.plumeExit);
    float across = min(outer, length(p.xz)) / radius;
    if (across > 1.6) return vec3(0.0);
    float dilution = ship.plumeExit * CLUSTER_NOZZLE / radius;
    vec3 swirl = vec3(p.x, (p.y + gasFlow()) * 0.35, p.z);
    return gasLight(
        Gas(small, across, dilution * dilution, swirl), shocked, heated)
        / CLUSTER_NOZZLE;
}

// Strumień od dyszy do gruntu; nad samym gruntem skręca i zanika.
vec3 freeJet(vec3 p, Wall wall) {
    float way = max(-p.y, 0.0);
    float radius = plumeRadiusAt(way);
    float across = length(p.xz) / radius;
    float height = ship.plumeHeight + dot(p, wall.up);
    if (across > 1.6 || height < 0.0) return vec3(0.0);
    float merged = hasCluster()
        ? smoothstep(2.0, 7.0, way / ship.plumeExit) : 1.0;
    float dilution = ship.plumeExit / radius;
    float straight = smoothstep(0.0, 0.9, height / wall.radius);
    float heated = 0.35 * exp(-height / wall.radius);
    float started = smoothstep(-0.3, 0.1, -p.y / ship.plumeExit);
    Gas gas = Gas(
        way, across, dilution * dilution,
        vec3(p.x, (p.y + gasFlow()) * 0.35, p.z));
    vec3 light = vec3(0.0);
    if (merged > 0.0) light += gasLight(gas, straight, heated) * merged;
    if (merged < 1.0)
        light += clusterJets(p, way, straight, heated) * (1.0 - merged);
    return light * started * mix(0.35, 1.0, straight);
}

// Strumień płynący po gruncie: grubieje i rzednie z odległością od miejsca
// uderzenia, a tuż nad nim jest najgorętszy, bo gaz tam wyhamował.
vec3 wallJet(vec3 p, Wall wall) {
    float height = ship.plumeHeight + dot(p, wall.up);
    vec3 aside = p - wall.center - wall.up * height;
    float reach = length(aside);
    vec3 direction = aside / max(reach, 1e-3);
    // Przy przechylonej rakiecie w jedną stronę gaz leci dalej.
    float pushed = max(1.0 + 1.3 * dot(direction, wall.along), 0.25);
    float way = wall.way + reach / pushed;
    float thickness = 0.42 * wall.radius + WALL_SPREAD * reach;
    float across = height / thickness;
    if (height < 0.0 || across > 1.6) return vec3(0.0);

    float dilution = ship.plumeExit / wall.radius;
    float spread = min(
        wall.radius * wall.radius
            / (2.0 * max(reach, 0.5 * wall.radius) * thickness), 1.0);
    float near = reach / wall.radius;
    float heated = 0.55 * exp(-near * near * 0.5);
    Gas gas = Gas(
        way, across, dilution * dilution * spread * pushed,
        vec3(0.0, height, (reach - gasFlow()) * 0.35)
            + direction * 4.0 * ship.plumeExit);
    return gasLight(gas, 0.0, heated) * (1.0 + 1.2 * heated);
}

// Światło płomienia na promieniu, najdalej do limit. up to góra w układzie
// rakiety, a shift przesunięcie próbek 0..1.
vec3 plumeLight(vec3 origin, vec3 ray, vec3 up, float limit, float shift) {
    if (ship.flame <= 0.0) return vec3(0.0);
    const vec3 axis = vec3(0.0, 1.0, 0.0);
    float tail = ship.plumeCore * PLUME_TAIL;
    Wall wall = wallBelow(up);
    float end = min(tail, wall.way + wall.radius);
    bool smoothGas = ship.plumeBurning <= 0.0;
    int freeSteps = smoothGas ? VACUUM_STEPS : PLUME_STEPS;
    int wallSteps = smoothGas ? VACUUM_STEPS : WALL_STEPS;
    vec3 sum = vec3(0.0);

    vec2 span = cylinderSpan(
        origin, ray, vec3(0.0), axis,
        -end, 0.3 * ship.plumeExit, plumeRadiusAt(end) * 1.5);
    span.y = min(span.y, limit);
    if (span.y > span.x) {
        // Najwięcej dzieje się przy osi, więc tam próbki są najgęstsze.
        float nearest = clamp(
            -dot(origin.xz, ray.xz) / (dot(ray.xz, ray.xz) + 1e-7),
            span.x, span.y);
        // Równe kąty widziane z odległości promienia strumienia: przy wąskiej
        // dyszy próbki leżą gęsto, a w szerokim ogonie rzadko.
        float core = plumeRadiusAt(
            max(-(origin.y + ray.y * nearest), 0.0));
        float first = atan((span.x - nearest) / core);
        float turn = (atan((span.y - nearest) / core) - first) / freeSteps;
        for (int i = 0; i < freeSteps; i++) {
            float side = tan(first + (float(i) + shift) * turn);
            float stride = core * (1.0 + side * side) * turn;
            sum += freeJet(origin + ray * (nearest + core * side), wall)
                * stride;
        }
    }

    if (wall.way < tail) {
        float reach = (tail - wall.way) * (1.0 + length(wall.along));
        float thickest = 0.42 * wall.radius + WALL_SPREAD * reach;
        span = cylinderSpan(
            origin, ray, wall.center, up, 0.0, thickest * 1.3, reach);
        span.y = min(span.y, limit);
        float stride = max(span.y - span.x, 0.0) / wallSteps;
        for (int i = 0; i < wallSteps && stride > 0.0; i++) {
            float at = span.x + (float(i) + shift) * stride;
            sum += wallJet(origin + ray * at, wall) * stride;
        }
    }
    return sum * ship.flame * flicker() / ship.plumeExit * 1.6;
}
