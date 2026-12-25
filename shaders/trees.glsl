// Drzewa: najwyżej jedno w kratce, korona z trzech brył. Rosną tam, gdzie
// na gruncie widać zarośla, a dalej niż kilometr zostaje z nich sam kolor.
// Promień idzie tylko przez kratki tuż nad gruntem, w który i tak trafił.

const float TREE_CELL = 8.0;            // m; mieści się w DETAIL_PERIOD
const float TALLEST_TREE = 11.0;        // m
const int SHADOW_CELLS = 9;

// Miejsce, wokół którego liczy się drzewa. Wektory są w układzie ciała,
// ustawione tak, że z to oś najbliższa pionu.
struct Forest {
    vec3 at;            // modulo DETAIL_PERIOD, m
    vec3 up;
    vec3 normal;        // gruntu
    vec3 toStar;
    vec3 east;
    vec3 north;
    vec2 place;         // względem platformy startowej, m
    float thick;        // 0 pusto, 1 las
};

struct Tree {
    vec3 base;          // względem Forest.at
    float height;       // m; 0 = nie ma drzewa
    float radius;       // korony
    float shade;        // odcień, 0..1
};

vec3 upright(vec3 v, vec3 up) {
    vec3 a = abs(up);
    return a.z >= max(a.x, a.y) ? v : a.x >= a.y ? v.yzx : v.zxy;
}

vec3 upsideBack(vec3 v, vec3 up) {
    vec3 a = abs(up);
    return a.z >= max(a.x, a.y) ? v : a.x >= a.y ? v.zxy : v.yzx;
}

Forest forestAt(Body body, Ground ground, vec2 place, float thick) {
    vec3 up = toBody(body, ground.up);
    vec3 east = normalize(cross(body.pole, ground.up));
    vec3 north = cross(ground.up, east);
    return Forest(
        upright(ground.detail, up), upright(up, up),
        upright(toBody(body, ground.normal), up),
        upright(toBody(body, body.toStar), up),
        upright(toBody(body, east), up), upright(toBody(body, north), up),
        place, thick);
}

Tree treeIn(Forest forest, vec2 cell) {
    ivec3 seed = ivec3(ivec2(mod(cell, DETAIL_PERIOD / TREE_CELL)), 5);
    Tree none = Tree(vec3(0.0), 0.0, 0.0, 0.0);
    float pick = hash(seed);
    if (pick > forest.thick) return none;

    vec2 aside = vec2(hash(seed + 11), hash(seed + 23)) - 0.5;
    vec3 base = vec3(
        (cell + 0.5 + 0.35 * aside) * TREE_CELL - forest.at.xy, 0.0);
    base.z = -dot(base.xy, forest.normal.xy) / forest.normal.z;
    vec2 place = forest.place
        + vec2(dot(base, forest.east), dot(base, forest.north));
    bool cleared = max(abs(place.x), abs(place.y)) < PAD_HALF + 30.0
        || (abs(place.x) < ROAD_HALF + 6.0 && abs(place.y) < ROAD_LENGTH);
    if (cleared) return none;

    vec3 where = upsideBack(forest.at + base, forest.up);
    if (pick > forest.thick * thicketAt(where, 1.0)) return none;
    float size = hash(seed + 37);
    return Tree(
        base, mix(3.5, TALLEST_TREE, size * size),
        mix(1.9, 3.3, hash(seed + 53)), hash(seed + 71));
}

// Jedna bryła korony na promieniu from + way * t: ile zakrywa piksela
// i kierunek jej powierzchni.
float leaves(
    vec3 center, float radius, float stretch, vec3 up, vec3 from, vec3 way,
    float pixel, vec3 grain, out vec3 normal
) {
    // Elipsoida w przestrzeni ściśniętej wzdłuż pionu jest kulą.
    float squeeze = 1.0 / stretch - 1.0;
    vec3 off = from - center;
    off += up * dot(off, up) * squeeze;
    vec3 along = way + up * dot(way, up) * squeeze;
    float t = -dot(off, along) / dot(along, along);
    vec3 nearest = off + along * t;
    float gap = length(nearest);
    normal = up;
    if (t < 0.0 || gap > radius * 1.25) return 0.0;
    float clumps = textureLod(
        noiseVolume, (grain + nearest) / 12.0, 0.0).g;
    float leafy = textureLod(noiseVolume, (grain + nearest) / 3.0, 0.0).g;
    clumps = mix(clumps, leafy, 0.4 * clamp(1.5 - 4.0 * pixel, 0.0, 1.0));
    float ragged = radius * (0.55 + 0.75 * clumps);
    float depth = sqrt(max(ragged * ragged - gap * gap, 0.0));
    normal = normalize(
        nearest - normalize(along) * depth
        + (clumps - 0.6) * radius * 2.2 * up);
    return clamp((ragged - gap) / pixel + 0.5, 0.0, 1.0);
}

// Pień: ile zakrywa piksela na promieniu from + way * t.
float trunk(Tree tree, vec3 up, vec3 from, vec3 way, float pixel) {
    vec3 off = from - tree.base;
    vec3 flatOff = off - up * dot(off, up);
    vec3 flatWay = way - up * dot(way, up);
    float t = -dot(flatOff, flatWay) / max(dot(flatWay, flatWay), 1e-6);
    float level = dot(off + way * t, up) / tree.height;
    if (t < 0.0 || level < -0.05 || level > 0.6) return 0.0;
    float radius = 0.035 * tree.height * (1.0 - 0.6 * level);
    float gap = length(flatOff + flatWay * t);
    return clamp((radius - gap) / pixel + 0.5, 0.0, 1.0);
}

// Kratki na promieniu od from (względem Forest.at), najdalej reach metrów.
// Zwraca kolor drzew przemnożony przez krycie i samo krycie. shadowOnly liczy
// tylko cień. eye to odległość kamery od from.
vec4 treesAlong(
    Forest forest, vec3 from, vec3 way, float reach, float eye, int cells,
    bool shadowOnly, vec3 star, vec3 sky
) {
    vec3 sum = vec3(0.0);
    float through = 1.0;
    vec2 start = (forest.at.xy + from.xy) / TREE_CELL;
    vec2 pace = way.xy / TREE_CELL;
    pace = mix(pace, vec2(1e-6), lessThan(abs(pace), vec2(1e-6)));
    vec2 cell = floor(start);
    vec2 side = step(0.0, pace);
    vec2 leave = (cell + side - start) / pace;
    float entered = 0.0;
    for (int i = 0; i < cells && entered < reach; i++) {
        Tree tree = treeIn(forest, cell);
        if (tree.height > 0.0) {
            float pixel = max((eye + entered) * scene.pixelAngle, 0.02)
                + (shadowOnly ? 0.25 : 0.0);
            int parts = shadowOnly ? 1 : 3;
            for (int part = 0; part < parts; part++) {
                float turn = tree.shade * 40.0 + float(part) * 2.6;
                vec3 aside = part == 0 ? vec3(0.0)
                    : (forest.east * cos(turn) + forest.north * sin(turn))
                        * tree.radius * 0.62;
                float level = part == 0 ? 0.66 : part == 1 ? 0.50 : 0.60;
                float radius = tree.radius * (part == 0 ? 0.9 : 0.72);
                vec3 normal;
                float covered = leaves(
                    tree.base + aside + forest.up * tree.height * level,
                    radius, 0.36 * tree.height / tree.radius, forest.up,
                    from, way, pixel, forest.at + tree.base, normal);
                if (covered <= 0.0) continue;
                if (!shadowOnly) {
                    float lit = 0.5 + 0.5 * dot(normal, forest.toStar);
                    float open = 0.45 + 0.55 * dot(normal, forest.up);
                    vec3 color = mix(
                        vec3(0.028, 0.050, 0.014), vec3(0.075, 0.085, 0.026),
                        tree.shade);
                    sum += through * covered * color
                        * (star * lit * lit * 0.9 + sky * max(open, 0.12));
                }
                through *= 1.0 - covered;
            }
            float wood = trunk(tree, forest.up, from, way, pixel);
            if (!shadowOnly)
                sum += through * wood * vec3(0.055, 0.042, 0.030)
                    * (star * 0.35 + sky * 0.5);
            through *= 1.0 - wood;
            if (through < 0.02) break;
        }
        entered = min(leave.x, leave.y);
        if (leave.x < leave.y) {
            cell.x += side.x * 2.0 - 1.0;
            leave.x += abs(1.0 / pace.x);
        } else {
            cell.y += side.y * 2.0 - 1.0;
            leave.y += abs(1.0 / pace.y);
        }
    }
    return vec4(sum, 1.0 - through);
}

// Cień drzew na gruncie w środku lasu.
float treeShadow(Forest forest) {
    float rise = dot(forest.toStar, forest.normal);
    if (forest.thick <= 0.0 || rise <= 0.02) return 0.0;
    return treesAlong(
        forest, vec3(0.0), forest.toStar, TALLEST_TREE / rise, 0.0,
        SHADOW_CELLS, true, vec3(0.0), vec3(0.0)).a;
}

// Drzewa przed punktem gruntu odległym od kamery o at.
vec4 treesBefore(
    Forest forest, Body body, vec3 up, vec3 ray, float at, vec3 star, vec3 sky
) {
    if (forest.thick <= 0.0) return vec4(0.0);
    vec3 way = upright(toBody(body, ray), up);
    float sinking = max(-dot(way, forest.normal), 0.004);
    float reach = min(min(TALLEST_TREE / sinking, at), 700.0);
    return treesAlong(
        forest, -way * reach, way, reach + TREE_CELL, at - reach,
        scene.cloudSteps / 3, false, star, sky);
}
