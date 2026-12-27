// Materiały modeli. Numery jak na początku bryla.py. Wzór powstaje z miejsca
// na powierzchni w metrach, więc jest ostry z każdej odległości.

const uint PAINT = 0u, ALUMINIUM = 1u, STEEL = 2u, NOZZLE_METAL = 3u;
const uint GOLD_FOIL = 4u, SOLAR_CELLS = 5u, GLASS = 6u, RUBBER = 7u;
const uint ABLATOR = 8u, FOAM = 9u, CONCRETE = 10u, CORRUGATED = 11u;
const uint LAMP = 12u, CARBON = 13u, SILVER_FOIL = 14u, WINDOWS = 15u;
const uint FABRIC = 16u, MESH = 17u, ASPHALT = 18u, BRICK = 19u;
const uint GRASS = 20u, BOULDER = 21u, CANOPY = 22u;

struct Material {
    vec3 color;
    float metal;        // 0 albo 1
    float rough;        // 0,05 lustro, 1 mat
    vec3 bend;          // przechylenie normalnej, w układzie modelu
    vec3 glow;
    vec2 slope;         // nachylenie rzeźby w kierunkach place
    float coat;         // ile lakieru na wierzchu, 0..1
};

Material basic(vec3 color, float metal, float rough) {
    return Material(
        color, metal, rough, vec3(0.0), vec3(0.0), vec2(0.0), 0.0);
}

// Ile z piksela (m) zajmuje linia o połowie szerokości halfWidth, odległa
// o gap. Cieńsza niż piksel blednie, zamiast migotać.
float strokeAt(float gap, float halfWidth, float pixel) {
    return clamp((halfWidth - gap) / pixel + 0.5, 0.0, 1.0)
        * min(2.0 * halfWidth / pixel, 1.0);
}

// Odległość do najbliższej linii siatki o oczku step.
float gridGap(float x, float step) {
    return abs(fract(x / step + 0.5) - 0.5) * step;
}

// To samo ze znakiem: po której stronie linii jest punkt.
float sideOfLine(float x, float step) {
    return (fract(x / step + 0.5) - 0.5) * step;
}

// Nachylenie ścianek rowka o połowie szerokości wide, m od jego środka.
float grooveSlope(float off, float wide) {
    float x = off / wide;
    return 1.6 * x * exp(-x * x);
}

// Nachylenie łebka nitu; off to miejsce względem jego środka.
vec2 domeSlope(vec2 off, float radius) {
    float share = dot(off, off) / (radius * radius);
    return share < 1.0 ? -0.9 * off / radius : vec2(0.0);
}

// Cienka blacha nigdy nie jest równa: między żebrami lekko się wybrzusza,
// co widać dopiero w odbiciach.
vec2 sheetWaves(vec2 place, float seed, float strength) {
    const float STEP = 0.07;
    vec3 q = vec3(place * vec2(1.9, 1.3), seed);
    float here = noise(q);
    return strength * vec2(
        noise(q + vec3(STEP, 0.0, 0.0)) - here,
        noise(q + vec3(0.0, STEP, 0.0)) - here) / STEP;
}

// Szczeliny między płytami, nity wzdłuż nich i zacieki pod nimi.
void addPanels(vec2 place, vec2 panels, float pixel, inout Material m) {
    if (panels.x <= 0.0 && panels.y <= 0.0) return;
    vec2 off = vec2(
        panels.x > 0.0 ? sideOfLine(place.x, panels.x) : 1e3,
        panels.y > 0.0 ? sideOfLine(place.y, panels.y) : 1e3);
    float across = abs(off.x), along = abs(off.y);
    float seam = max(
        strokeAt(across, 0.004, pixel), strokeAt(along, 0.004, pixel));
    vec2 rivet = vec2(gridGap(place.x, 0.07), gridGap(place.y, 0.07));
    float rows = max(
        strokeAt(length(vec2(across - 0.03, rivet.y)), 0.006, pixel),
        strokeAt(length(vec2(along - 0.03, rivet.x)), 0.006, pixel));
    m.color *= 1.0 - 0.6 * seam - 0.22 * rows;
    m.rough = mix(m.rough, 0.8, seam);
    // Sąsiednie płyty nigdy nie mają identycznego odcienia.
    vec2 number = floor(place / max(panels, vec2(1e-3)) + 0.5)
        * step(vec2(1e-3), panels);
    float tone = hash(ivec3(number, 7));
    m.color *= 0.95 + 0.08 * tone;
    m.rough *= 0.88 + 0.24 * tone;

    // Woda i sadza spływają od poziomych łączeń w dół.
    if (panels.y > 0.0) {
        float below = fract(-place.y / panels.y) * panels.y;
        float drop = noise(vec3(place.x * 26.0, number.y * 3.0, 4.0));
        m.color *= 1.0 - 0.22 * smoothstep(0.55, 0.9, drop)
            * exp(-below / 0.35);
    }

    // Rzeźba znika, zanim zmieści się w jednym pikselu.
    float seen = clamp(0.012 / pixel - 0.3, 0.0, 1.0);
    if (seen <= 0.0) return;
    m.slope += seen * vec2(
        grooveSlope(off.x, 0.006), grooveSlope(off.y, 0.006));
    vec2 near = vec2(
        sideOfLine(place.x, 0.07), sideOfLine(place.y, 0.07));
    m.slope += seen * (
        domeSlope(vec2(across - 0.03, near.y), 0.008)
            * vec2(sign(off.x), 1.0)
        + domeSlope(vec2(near.x, along - 0.03), 0.008)
            * vec2(1.0, sign(off.y)));
}

// Pognieciona folia: każda zmarszczka odbija inny kawałek nieba.
vec3 crumple(vec3 p, float size, float pixel) {
    float seen = clamp(size / pixel * 0.25, 0.0, 1.0);
    vec3 bent = vec3(0.0);
    for (int i = 0; i < 2; i++) {
        vec3 q = p / size;
        bent += (vec3(
            abs(noise(q) - 0.5), abs(noise(q.yzx + 17.0) - 0.5),
            abs(noise(q.zxy + 41.0) - 0.5)) - 0.12) * 2.0;
        size *= 0.4;
    }
    return bent * seen;
}

// Brud w dużych plamach i drobne smugi spływające po ścianie.
float grimeAt(vec3 p, vec2 place, float seed) {
    return 0.55 * noise(p * 0.9 + seed)
        + 0.45 * noise(vec3(place.x * 7.0, place.y * 0.6, seed));
}

Material solarCells(vec2 place, float pixel, vec3 frame) {
    const float cell = 0.125;
    vec2 off = abs(fract(place / cell) - 0.5) * cell;
    // Ogniwa mają ścięte rogi, a między nimi widać podłoże.
    float edge = max(max(off.x, off.y) - 0.0600, off.x + off.y - 0.112);
    float inside = clamp(0.5 - edge / pixel, 0.0, 1.0);
    float wires = strokeAt(gridGap(place.x, cell / 24.0), 0.00025, pixel);
    float bars = strokeAt(gridGap(place.y, cell / 3.0), 0.0011, pixel);
    float tone = hash(ivec3(floor(place / cell), 3));
    vec3 silicon = mix(
        vec3(0.004, 0.008, 0.030), vec3(0.007, 0.013, 0.046), tone);
    silicon = mix(silicon, vec3(0.42), max(0.5 * wires, bars));
    // Każde ogniwo leży odrobinę inaczej pod wspólną szybą.
    Material m = basic(mix(frame, silicon, inside), 0.0, 0.3);
    m.slope = 0.012 * inside * (vec2(
        tone, hash(ivec3(floor(place / cell), 8))) - 0.5);
    m.coat = 1.0;
    return m;
}

// Rzędy okien na ścianie budynku; nocą część świeci.
Material windowWall(
    vec2 place, vec2 panels, vec3 wall, float pixel, float night, float seed
) {
    vec2 step2 = max(panels, vec2(0.5));
    vec2 number = floor(place / step2);
    vec2 off = abs(fract(place / step2) - 0.5) * step2;
    float edge = max(off.x - 0.36 * step2.x, off.y - 0.30 * step2.y);
    float inside = clamp(0.5 - edge / pixel, 0.0, 1.0);
    float frame = strokeAt(abs(edge), 0.035, pixel);
    vec3 color = mix(wall, vec3(0.02, 0.026, 0.032), inside);
    color = mix(color, vec3(0.16), frame);
    float who = hash(ivec3(number, int(seed * 97.0)));
    vec3 lit = who > 0.62
        ? mix(vec3(1.0, 0.72, 0.42), vec3(0.85, 0.95, 1.0), fract(who * 9.0))
        : vec3(0.0);
    Material m = basic(color, 0.0, mix(0.75, 0.08, inside));
    m.glow = lit * inside * night * 0.55;
    return m;
}

// Czasza spadochronu. W place.x jest numer klina z ułamkiem, w place.y metry
// od szczytu, a poniżej zera linka. Wzory trzymają się tkaniny, więc nie
// płyną, gdy czasza się rusza.
Material canopyCloth(
    vec3 white, vec3 p, vec2 place, float radius, float pixel
) {
    const float GORES = 20.0, PANEL = 1.1;      // klinów, m
    if (place.y < 0.0)
        return basic(white, 0.0, 1.0);
    float gore = floor(place.x);
    float width = 2.0 * PI * place.y / GORES;
    float side = (0.5 - abs(place.x - gore - 0.5)) * width;
    float down = place.y / radius;
    float turn = 2.0 * PI * place.x / GORES;
    vec3 spread = vec3(place.y * vec2(cos(turn), sin(turn)), 0.0);

    bool dyed = down > 0.94 || down > 0.24 && mod(gore, 4.0) < 2.0;
    vec3 color = dyed ? vec3(0.62, 0.085, 0.012) : white;
    float panel = floor(place.y / PANEL);
    color *= (0.93 + 0.12 * hash(ivec3(gore, panel, 5)))
        * (0.90 + 0.18 * noise(spread * 0.9));
    // Na szwie są cztery warstwy materiału i taśma.
    float seam = max(
        strokeAt(side, 0.035, pixel),
        max(0.7 * strokeAt(gridGap(place.y, PANEL), 0.022, pixel),
            strokeAt(radius - place.y, 0.09, pixel)));
    color *= 1.0 - 0.45 * seam;

    // Szew ściąga nylon w krótkie zmarszczki, a środek klina faluje.
    float pucker = noise(vec3(place.y * 5.0, side * 1.3, 2.0)) - 0.5;
    float height = 0.10 * noise(spread * 1.4)
        + 0.09 * pucker * exp(-side / 0.45);
    vec3 alongX = dFdx(p), alongY = dFdy(p);
    vec3 facing = cross(alongX, alongY);
    float area = dot(facing, facing);
    vec3 slope = (cross(alongY, facing) * dFdx(height)
        + cross(facing, alongX) * dFdy(height)) / max(area, 1e-12);
    slope *= min(1.0, 0.8 / max(length(slope), 1e-4))
        * clamp(0.12 / pixel, 0.0, 1.0);
    Material m = basic(color, 0.0, 0.75);
    m.bend = -slope;
    return m;
}

// kind to numer materiału, p miejsce w modelu, a night 0..1.
Material materialAt(
    uint kind, vec3 color, vec3 p, vec2 place, vec2 panels, float pixel,
    float seed, float night
) {
    if (kind == CANOPY)
        return canopyCloth(color, p, place, panels.x, pixel);
    float grime = grimeAt(p, place, seed);
    Material m = basic(color, 0.0, 0.5);
    if (kind == PAINT) {
        m.color *= 0.88 + 0.17 * grime;
        m.rough = 0.42 + 0.2 * grime;
        // Czysty lakier błyszczy, zakurzony matowieje.
        m.coat = 1.0 - 0.55 * smoothstep(0.45, 0.75, grime);
        m.slope = sheetWaves(place, seed, 0.010);
    } else if (kind == ALUMINIUM) {
        // Drobne rysy po walcowaniu.
        float grain = noise(vec3(place.x * 260.0, place.y * 4.0, seed));
        m.metal = 1.0;
        m.color *= 0.84 + 0.22 * grime;
        m.rough = 0.27 + 0.2 * grime
            + 0.12 * (grain - 0.5) * clamp(0.005 / pixel, 0.0, 1.0);
        m.slope = sheetWaves(place, seed, 0.012);
    } else if (kind == STEEL) {
        // Szczotkowana wzdłuż obwodu.
        float brush = noise(vec3(place.x * 3.0, place.y * 420.0, seed));
        float seen = clamp(0.004 / pixel, 0.0, 1.0);
        m.metal = 1.0;
        m.color *= 0.90 + 0.12 * grime;
        m.rough = 0.15 + 0.16 * grime + 0.1 * (brush - 0.5) * seen;
        m.slope = sheetWaves(place, seed, 0.022);
        // Spaw ma po bokach słomkowy i niebieski ślad żaru.
        if (panels.y > 0.0) {
            float weld = gridGap(place.y, panels.y);
            m.color *= mix(vec3(1.0), vec3(1.04, 0.86, 0.62),
                0.55 * exp(-pow((weld - 0.022) / 0.012, 2.0)));
            m.color *= mix(vec3(1.0), vec3(0.72, 0.82, 1.08),
                0.5 * exp(-pow((weld - 0.045) / 0.012, 2.0)));
        }
    } else if (kind == NOZZLE_METAL) {
        // Przegrzany metal: błękit i słoma w pasach, a przy wylocie sadza.
        float band = noise(vec3(place.y * 5.0, 0.3, seed)) + 0.25 * grime;
        m.metal = 1.0;
        m.color *= mix(
            vec3(0.85, 0.88, 1.05), vec3(1.10, 0.90, 0.66),
            smoothstep(0.35, 0.8, band));
        m.rough = 0.3 + 0.2 * grime;
        // Rurki chłodzące ściankę.
        float tubes = clamp(0.005 / pixel - 0.6, 0.0, 1.0);
        m.color *= 1.0 - 0.3 * tubes
            * pow(abs(sin(place.x * PI / 0.016)), 8.0);
        m.slope.x = 0.45 * tubes * sin(place.x * 2.0 * PI / 0.016);
    } else if (kind == GOLD_FOIL || kind == SILVER_FOIL) {
        m.metal = 1.0;
        m.rough = 0.24;
        m.bend = crumple(p, 0.11, pixel);
        float tape = strokeAt(gridGap(place.y, 0.62), 0.012, pixel);
        m.color *= 1.0 - 0.35 * tape;
    } else if (kind == SOLAR_CELLS) {
        m = solarCells(place, pixel, color);
    } else if (kind == GLASS) {
        m.rough = 0.05;
        m.glow = vec3(1.0, 0.72, 0.42) * 0.05 * night;
    } else if (kind == RUBBER) {
        m.color *= 0.85 + 0.3 * grime;
        m.rough = 0.85;
    } else if (kind == ABLATOR) {
        // Plaster miodu wypełniony żywicą, nadpalony w plamy.
        vec2 cell = fract(place / 0.045 + vec2(
            0.0, 0.5 * mod(floor(place.x / 0.045), 2.0))) - 0.5;
        float comb = clamp(0.02 / pixel - 0.5, 0.0, 1.0)
            * smoothstep(0.36, 0.5, max(abs(cell.x), abs(cell.y)));
        m.color *= (0.7 + 0.6 * grime) * (1.0 - 0.35 * comb);
        m.rough = 0.9;
    } else if (kind == FOAM) {
        m.color *= 0.84 + 0.3 * grime;
        m.rough = 0.95;
        m.bend = 0.35 * crumple(p, 0.05, pixel);
    } else if (kind == CONCRETE) {
        float stains = noise(p * 0.35 + seed) * noise(p * 1.7 + 9.0);
        float grains = noise(p * 23.0);
        float seen = clamp(0.04 / pixel, 0.0, 1.0);
        m.color *= (0.72 + 0.65 * stains) * (1.0 + 0.2 * seen
            * (grains - 0.5));
        m.rough = 0.92;
    } else if (kind == CORRUGATED) {
        float wave = place.x * 2.0 * PI / 0.24;
        float seen = clamp(0.09 / pixel - 0.3, 0.0, 1.0);
        m.bend = vec3(cos(wave) * 0.55 * seen);
        m.color *= (0.82 + 0.26 * grime);
        m.rough = 0.5;
    } else if (kind == LAMP) {
        m.glow = color * (0.25 + 9.0 * night);
    } else if (kind == CARBON) {
        float weave = step(0.5, fract(
            (floor(place.x / 0.006) + floor(place.y / 0.006)) * 0.5));
        float seen = clamp(0.004 / pixel - 0.5, 0.0, 1.0);
        m.color *= 1.0 + 0.6 * (weave - 0.5) * seen;
        m.rough = 0.38;
        m.coat = 1.0;
        m.slope = sheetWaves(place, seed, 0.006);
    } else if (kind == WINDOWS) {
        return windowWall(place, panels, color, pixel, night, seed);
    } else if (kind == FABRIC) {
        m.color *= 0.9 + 0.2 * grime;
        m.rough = 1.0;
        m.bend = 0.25 * crumple(p, 0.2, pixel);
    } else if (kind == ASPHALT) {
        float grains = noise(p * 31.0);
        float seen = clamp(0.03 / pixel, 0.0, 1.0);
        m.color *= (0.7 + 0.6 * noise(p * 0.22))
            * (1.0 + 0.35 * seen * (grains - 0.5));
        m.rough = 0.95;
    } else if (kind == BRICK) {
        const vec2 brick = vec2(0.25, 0.075);
        vec2 q = place / brick;
        q.x += 0.5 * mod(floor(q.y), 2.0);
        vec2 off = (0.5 - abs(fract(q) - 0.5)) * brick;
        float joint = strokeAt(min(off.x, off.y), 0.006, pixel);
        m.color *= 0.75 + 0.5 * hash(ivec3(floor(q), 11));
        m.color = mix(m.color, vec3(0.32), 0.8 * joint);
        m.rough = 0.9;
    } else if (kind == BOULDER) {
        // Barwa pyłu, a w niej ziarna i pęknięcia.
        float grains = noise(p * 14.0 + seed) - 0.5;
        float seen = clamp(0.05 / pixel, 0.0, 1.0);
        m.color *= (0.80 + 0.4 * grime) * (1.0 + 0.7 * seen * grains);
        m.rough = 0.95;
        m.bend = 0.5 * crumple(p, 0.32, pixel) + 0.5 * crumple(p, 0.07, pixel);
    } else if (kind == GRASS) {
        m.color *= (0.6 + 0.8 * noise(p * 0.18))
            * (0.8 + 0.4 * noise(p * 5.0));
        m.rough = 1.0;
    }
    bool plated = kind == PAINT || kind == ALUMINIUM || kind == STEEL
        || kind == CONCRETE || kind == CORRUGATED;
    if (plated) addPanels(place, panels, pixel, m);
    return m;
}
