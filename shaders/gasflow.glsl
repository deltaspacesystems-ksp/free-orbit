// Ruch chmur planety gazowej. Każdy równoleżnikowy prąd niesie chmury
// z własną prędkością, a między nimi siedzą wiry; część z nich to burze.

const float JET_WIDTH = PI / 15.0;      // prądów jest 15, środkowy na równiku
const float VORTEX_WIND = 100.0;        // m/s na skraju wiru
const float SPOT_FLASH_EVERY = 0.6;     // s
const int FLASHES = 5;                  // tyle ognisk ma jedna burza

// Chmury w okolicy.
struct GasPlace {
    vec3 color;
    float high;         // jak wysoko sięgają według mapy, 0..1
    float raised;       // i o ile unosi je wir
    float wild;         // jak burzliwy jest prąd, 0..1
    float roof;         // wierzch chmur w miejscu at, 0..1 warstwy
    vec3 slope;         // i jego nachylenie, 1/m
    vec3 at;            // m, jak w toBody
    float lumpy;        // ile jest kłębów, 0..1
    vec2 drift;         // cosinus i sinus drogi z prądem
    vec4 vortex;        // kierunek środka i promień, m; 0 = nie ma wiru
    float flatness;        // ile razy wir jest szerszy niż wyższy
    float spin;         // obrót wiru, rad
    float tint;         // o ile wir jest jaśniejszy od okolicy
    float thunder;      // 0..1
    vec4 flash[FLASHES];    // miejsca błysków jak w toBody i jasność
};

vec3 turnedEast(vec3 q, vec2 drift) {
    return vec3(
        q.x * drift.x - q.y * drift.y, q.y * drift.x + q.x * drift.y, q.z);
}

// Odległość od środka wiru, 1 na skraju.
float inVortex(GasPlace place, vec3 q) {
    vec3 off = q - place.vortex.xyz * length(q);
    off.z *= place.flatness;
    return length(off) / place.vortex.w;
}

// Punkt q w układzie, który płynie razem z chmurami.
vec3 withFlow(GasPlace place, vec3 q) {
    q = turnedEast(q, place.drift);
    if (place.vortex.w <= 0.0) return q;
    // Środek obraca się szybciej, więc smugi zwijają się w spiralę.
    float inner = max(1.0 - inVortex(place, q), 0.0);
    float angle = place.spin + 5.0 * inner * inner;
    vec3 axis = place.vortex.xyz;
    return mix(axis * dot(axis, q), q, cos(angle))
        + cross(axis, q) * sin(angle);
}

// Wir w kratce, w której leży punkt q płynący z prądem numer row.
void findVortex(Body body, vec3 q, float row, inout GasPlace place) {
    float latitude = row * JET_WIDTH;
    float columns = floor(0.8 * (2.0 * PI) / JET_WIDTH * cos(latitude));
    if (columns < 3.0) return;
    float column = floor((atan(q.x, q.y) / (2.0 * PI) + 0.5) * columns);
    ivec3 cell = ivec3(int(column), int(row), 37);
    float size = hash(cell);
    if (size < 0.4) return;
    size = (size - 0.4) / 0.6;
    float longitude =
        ((column + 0.4 + 0.2 * hash(cell + 3)) / columns - 0.5) * (2.0 * PI);
    place.vortex = vec4(
        cos(latitude) * sin(longitude), cos(latitude) * cos(longitude),
        -sin(latitude),
        body.radius * JET_WIDTH * mix(0.10, 0.36, size * size));
    float away = abs(latitude);
    place.thunder = float(
        hash(cell + 11) < body.thunderShare
        && away > body.thunderFrom - 0.5 * JET_WIDTH
        && away < body.thunderTo + 0.5 * JET_WIDTH);
    place.tint = mix(0.78, 1.18, hash(cell + 7));
}

// Błyski burzy. Biją w chmurach wodnych, u spodu warstwy, i rozświetlają
// kłęby nad sobą.
void addFlashes(Body body, inout GasPlace place) {
    vec3 axis = place.vortex.xyz;
    vec3 east = normalize(cross(vec3(0.0, 0.0, -1.0), axis));
    vec3 north = cross(axis, east);
    ivec3 seed = ivec3(floor(axis * 997.0));
    for (int i = 0; i < FLASHES; i++) {
        float beat = scene.clock / SPOT_FLASH_EVERY
            + hash(seed + ivec3(i, 0, 5));
        ivec3 slot = seed + ivec3(i, int(floor(beat)), 19);
        float turn = (2.0 * PI) * hash(slot);
        float reach = 0.6 * place.vortex.w * sqrt(hash(slot + 3));
        vec3 spot = axis * (body.radius
                + mix(body.cloudBottom, body.cloudTop, 0.3))
            + reach * (east * cos(turn) + north * sin(turn) / place.flatness);
        place.flash[i] = vec4(
            turnedEast(spot, vec2(place.drift.x, -place.drift.y)),
            place.thunder * (0.4 + hash(slot + 9))
                * flicker((fract(beat) - 0.4) * SPOT_FLASH_EVERY));
    }
}

// Smugi: długie pasma chmur, które wirujący przepływ rozciągnął i pozwijał
// jak śmietankę w kawie, około -0,5..0,5. Przepływ opisuje funkcja prądu,
// więc nic się w nim nie zbiera ani nie znika.
float gasStreaks(vec3 q, float thick, float wild, float pixel) {
    vec3 up = normalize(q);
    vec3 east = normalize(cross(vec3(0.0, 0.0, -1.0), up) + 1e-5);
    vec3 north = cross(up, east);
    float size = 40.0 * thick;
    for (int i = 0; i < 5; i++) {
        vec3 p = q + 1.7e6 * float(i);
        float reach = 0.12 * size;
        float here = fractalNoise(p, size, 1, pixel);
        float slopeEast =
            (fractalNoise(p + east * reach, size, 1, pixel) - here) / 0.12;
        float slopeNorth =
            (fractalNoise(p + north * reach, size, 1, pixel) - here) / 0.12;
        q += (east * slopeNorth - north * 0.7 * slopeEast)
            * size * 0.30 * mix(0.35, 1.0, wild);
        size *= 0.52;
    }
    return fractalNoise(
        TURNED * (q * vec3(1.0, 1.0, mix(7.0, 3.0, wild))),
        30.0 * thick, 7, pixel);
}

// Dopisuje prąd i wir w punkcie q. Ich brzegi to losowanie przez shift,
// więc na obrazie sąsiednie prądy płynnie się przenikają.
void addFlow(Body body, vec3 q, float shift, inout GasPlace place) {
    place.drift = vec2(1.0, 0.0);
    place.vortex = vec4(0.0);
    place.flatness = 1.0;
    place.spin = place.thunder = place.raised = 0.0;
    place.wild = 0.6;
    place.tint = 1.0;
    for (int i = 0; i < FLASHES; i++) place.flash[i] = vec4(0.0);

    float hours = body.weatherAge * 3600.0;
    vec3 moving = q;
    if (body.spotHeight > 0.0) {
        place.vortex = vec4(body.spotAt, body.spotWidth);
        place.flatness = body.spotWidth / body.spotHeight;
        place.thunder = body.spotThunder;
        if (inVortex(place, q) > 1.0 - 0.2 * shift) {
            place.vortex = vec4(0.0);
            place.flatness = 1.0;
            place.thunder = 0.0;
        } else {
            place.color *= body.spotTint;
        }
    }
    if (place.vortex.w <= 0.0) {
        float latitude = asin(clamp(-q.z / length(q), -1.0, 1.0));
        float row = round(latitude / JET_WIDTH + 0.25 * (shift - 0.5));
        place.wild = mod(row, 2.0) == 0.0 ? 0.25 : 1.0;
        float speed = body.jet * (row == 0.0
            ? 1.0 : mod(row, 2.0) == 0.0 ? 0.25 : -0.2);
        float angle = speed * hours
            / (body.radius * max(cos(row * JET_WIDTH), 0.1));
        place.drift = vec2(cos(angle), sin(angle));
        moving = turnedEast(q, place.drift);
        findVortex(body, moving, row, place);
    }
    if (place.vortex.w <= 0.0) return;
    float across = inVortex(place, moving);
    if (across > 1.0 - 0.25 * shift) {
        place.vortex = vec4(0.0);
        place.thunder = 0.0;
        return;
    }
    // Na północy wyże kręcą się w prawo, na południu w lewo.
    place.spin = sign(place.vortex.z) * VORTEX_WIND * hours / place.vortex.w;

    // Spiralne ramiona, obniżony brzeg i oko.
    vec3 axis = place.vortex.xyz;
    vec3 east = normalize(cross(vec3(0.0, 0.0, -1.0), axis));
    float around = atan(
        dot(moving, cross(axis, east)) * place.flatness, dot(moving, east));
    float arms = cos(2.0 * (around + place.spin) + 11.0 * sqrt(across));
    float inside = 1.0 - across;
    float rim = (across - 0.88) / 0.07;
    float eye = across / 0.10;
    float strength = max(body.gasContrast, place.thunder);
    place.raised = strength * (0.22 * arms * sqrt(inside) - 0.16 * exp(-rim * rim)
        + 0.12 * inside - 0.30 * exp(-eye * eye) * (1.0 - place.thunder))
        + 0.30 * place.thunder * smoothstep(0.0, 0.5, inside);
    place.color *= mix(
            1.0, place.tint, strength * smoothstep(0.0, 0.3, inside))
        * (1.0 + 0.16 * strength * arms * sqrt(inside));
    if (place.thunder <= 0.0) return;
    // Burza wypycha w górę świeży, biały lód.
    float most = max(place.color.r, max(place.color.g, place.color.b));
    place.color = mix(
        place.color, vec3(most), 0.5 * smoothstep(0.0, 0.6, inside));
    addFlashes(body, place);
}

// Światło błysków w punkcie q.
vec3 gasFlash(Body body, GasPlace place, vec3 q) {
    if (place.thunder <= 0.0) return vec3(0.0);
    float reach = 0.8 * (body.cloudTop - body.cloudBottom);
    float light = 0.0;
    for (int i = 0; i < FLASHES; i++) {
        if (place.flash[i].w < 0.01) continue;
        vec3 off = (q - place.flash[i].xyz) / reach;
        light += place.flash[i].w * exp(-dot(off, off));
    }
    return LIGHTNING * 25.0 * light;
}
