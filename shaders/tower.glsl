// Kratowa wieża startowa obok platformy, wysoka jak stojąca tam rakieta.
// Własny układ: środek u podstawy, +Y w górę, +X w stronę rakiety. Stoi
// tylko tam, gdzie jest powietrze: na Księżyc nikt jej nie zawiózł.

const float TOWER_HALF = 3.4;           // m, połowa szerokości
const float TOWER_FLOOR = 6.0;          // m, wysokość piętra
const float TOWER_CLEARANCE = 7.0;      // m od kadłuba do ściany wieży
const float TOWER_VISIBLE = 6000.0;     // m
const int TOWER_STEPS = 72;

float towerHeight() { return rocketLength() * 1.1 + 5.0; }

float towerReach() { return TOWER_HALF + TOWER_CLEARANCE; }

bool hasTower(Body body) {
    return body.kind == WITH_LAUNCH_PAD && body.atmosphereTop > 0.0
        && dot(body.pad, body.pad) < TOWER_VISIBLE * TOWER_VISIBLE;
}

// Belka o przekroju kwadratowym; q to odległości od jej osi.
float beam(vec2 q, float halfSize) {
    vec2 off = abs(q) - halfSize;
    return max(off.x, off.y);
}

float towerDistance(vec3 p) {
    const float slope = 2.0 * TOWER_HALF / TOWER_FLOOR;
    float height = towerHeight();
    vec2 q = abs(p.xz);
    float level = abs(mod(p.y, TOWER_FLOOR) - 0.5 * TOWER_FLOOR);
    // Odległość od najbliższej ściany i miejsce wzdłuż niej.
    vec2 wall = q.x > q.y
        ? vec2(q.x - TOWER_HALF, q.y) : vec2(q.y - TOWER_HALF, q.x);
    float columns = beam(q - TOWER_HALF, 0.26);
    float girders = beam(vec2(wall.x, 0.5 * TOWER_FLOOR - level), 0.17);
    float across =
        (wall.y - slope * level) / sqrt(1.0 + slope * slope);
    float braces = beam(vec2(wall.x, across), 0.09);
    float outside = wall.y - TOWER_HALF;
    float frame = min(columns, max(min(girders, braces), outside));
    float shaft = max(q.x, q.y) - 1.2;
    float tower = max(min(frame, shaft), p.y - height);

    // Dwa pomosty do rakiety.
    float bridges = 1e9;
    for (int i = 0; i < 2; i++) {
        float up = rocketLength() * (i == 0 ? 0.48 : 0.82);
        float bridge = beam(vec2(p.y - up, p.z), 0.9);
        bridges = min(bridges, max(
            bridge, abs(p.x - 0.5 * towerReach()) - 0.5 * towerReach()));
    }
    return min(tower, bridges);
}

// Środek podstawy wieży względem kamery i jej osie w świecie.
mat3 towerAxes(Body body, out vec3 base) {
    vec3 up = normalize(
        body.up * (body.radius + body.altitude) + body.pad);
    vec3 east = normalize(cross(body.pole, up));
    base = body.pad
        - east * (ship.hullRadius + TOWER_CLEARANCE + TOWER_HALF);
    return mat3(east, up, cross(east, up));
}

// Ile promienia zajmuje wieża i gdzie go przecina, jak marchRocket.
RocketHit marchTower(vec3 origin, vec3 ray, float width) {
    RocketHit hit = RocketHit(0.0, 0.0);
    float reach = towerReach();
    vec3 low = vec3(-TOWER_HALF - 0.3, 0.0, -TOWER_HALF - 0.3);
    vec3 high = vec3(reach, towerHeight(), TOWER_HALF + 0.3);
    vec3 first = (low - origin) / ray;
    vec3 second = (high - origin) / ray;
    vec3 near = min(first, second);
    vec3 far = max(first, second);
    float at = max(max(near.x, near.y), max(near.z, 0.0));
    float end = min(far.x, min(far.y, far.z));
    for (int i = 0; i < TOWER_STEPS && at < end; i++) {
        float gap = towerDistance(origin + ray * at);
        if (gap < 0.01) return RocketHit(at, 1.0);
        float covered = 1.0 - gap / max(at * width, 1e-4);
        if (covered > hit.covered) hit = RocketHit(at, covered);
        at += max(gap * 0.9, 0.01);
    }
    return hit;
}

// Cień wieży w punkcie odległym od kamery o offset.
float towerShadow(Body body, vec3 offset) {
    if (!hasTower(body)) return 0.0;
    vec3 base;
    mat3 axes = towerAxes(body, base);
    vec3 p = (offset - base) * axes;
    float farthest = 14.0 * towerHeight();
    if (dot(p, p) > farthest * farthest) return 0.0;
    return marchTower(
        p + vec3(0.0, 0.05, 0.0), body.toStar * axes,
        scene.starAngle).covered;
}

// Światło wieży (rgb) i ile piksela zajmuje (a); hit to odległość gruntu,
// a gdy wieża jest bliżej, to jej.
vec4 drawTower(int index, vec3 ray, inout float hit) {
    Body body = scene.bodies[index];
    if (!hasTower(body)) return vec4(0.0);
    vec3 base;
    mat3 axes = towerAxes(body, base);
    vec3 origin = -base * axes;
    vec3 along = ray * axes;
    RocketHit tower = marchTower(origin, along, scene.pixelAngle);
    if (tower.covered <= 0.0 || tower.at >= hit) return vec4(0.0);

    vec3 p = origin + along * tower.at;
    vec2 e = vec2(0.02, 0.0);
    vec3 normal = normalize(vec3(
        towerDistance(p + e.xyy) - towerDistance(p - e.xyy),
        towerDistance(p + e.yxy) - towerDistance(p - e.yxy),
        towerDistance(p + e.yyx) - towerDistance(p - e.yyx)));
    bool frame = max(abs(p.x), abs(p.z)) > TOWER_HALF - 0.4;
    // Minia na stali, z zaciekami rdzy.
    float rust = noise(p * vec3(1.7, 0.35, 1.7));
    vec3 color = frame
        ? mix(vec3(0.21, 0.052, 0.03), vec3(0.09, 0.035, 0.02), rust)
        : vec3(0.10);
    float sunHeight = dot(axes[1], body.toStar);
    vec3 star = sunlight(body, 0.0, sunHeight)
        * cloudShadow(index, axes[1] * body.radius, 0.0, sunHeight);
    vec3 fire = engineLight(toRocket(ship.rocket + ray * tower.at));
    vec3 lit = color / PI
            * (SUN * star * max(dot(normal, body.toStar * axes), 0.0) + fire)
        + color * skyLight(body, sunHeight) * (0.65 + 0.35 * normal.y);
    if (tower.covered >= 1.0) hit = tower.at;
    return vec4(lit, tower.covered);
}
