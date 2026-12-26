const float ROCKET_VISIBLE = 5000.0;    // m, dalej jest mniejsza niż piksel

const int MAX_SHIPS = 7;                // jak Most w Fleet.cs

// Jedna rakieta; pola jak w bloku Scene. Bajty jak ShipData w Fleet.cs.
struct Ship {
    vec3 rocket;
    float flame;
    vec4 rotation;
    vec3 paint;
    float hullRadius;
    vec3 accent;
    float finSpan;
    float tankLength;
    float noseLength;
    float wingSpan;
    float wingChord;
    float crashAge;
    float skin;
    float plumeExit;
    float fireRed;
    float fireGreen;
    float plumeLength;
    float fireBlue;
    float firstFlow;
    float flowCount;
    float plumeHeight;
    float unused0;
    float unused1;
};

const int MAX_FLOWS = 16;               // jak Most w Flames.cs
const int FLOW_NOZZLES = 10;            // jak MostNozzles

// Płomień jednego silnika. Bajty układa Flames.cs.
struct Flow {
    vec3 place;         // wylot w układzie rakiety, m
    float nozzles;      // ile dysz
    float exit;         // promień wylotu jednej dyszy, m
    float radius;       // promień strumienia po rozprężeniu, m
    float cell;         // odstęp diamentów uderzeniowych, m
    float reach;        // długość całego płomienia, m
    float spread;       // tangens kąta rozchodzenia się gazu
    float shock;        // siła diamentów 0..1
    float burning;      // dopalanie w tlenie z powietrza 0..1
    float kind;         // paliwo, FlameKind z Plume.cs
    float together;     // promień dyszy o polu wszystkich razem, m
    float widest;       // odległość najdalszej dyszy od osi, m
    float seed;
    float swivel;       // ukos dysz, dwie liczby po 12 bitów
    vec4 pairs[FLOW_NOZZLES / 2];   // x i z dwóch dysz
};

layout(set = 0, binding = 15, std430) readonly buffer Fleet {
    vec4 count;         // X rakiet innych graczy, Y dalszych niż własna
    Ship ships[MAX_SHIPS];
    Flow flows[MAX_FLOWS];
} fleet;

Ship ownShip() {
    return Ship(
        scene.rocket, scene.flame, scene.rotation, scene.paint,
        scene.hullRadius, scene.accent, scene.finSpan, scene.tankLength,
        scene.noseLength, scene.wingSpan, scene.wingChord, scene.crashAge,
        scene.skin, scene.plumeExit, scene.fireRed, scene.fireGreen,
        scene.plumeLength, scene.fireBlue, scene.firstFlow,
        scene.flowCount, scene.plumeHeight, 0.0, 0.0);
}

// Rakieta, którą opisują wszystkie funkcje poniżej. Kto rysuje cudzą, ten
// po sobie przywraca własną.
Ship ship = ownShip();

// Obrót ze świata do układu rakiety.
vec3 toRocket(vec3 v) {
    vec3 axis = -ship.rotation.xyz;
    return v + 2.0 * cross(axis, cross(axis, v) + ship.rotation.w * v);
}

// Odcinek promienia w walcu wokół osi up przechodzącej przez center, od
// wysokości bottom do top; pusty, gdy y <= x.
vec2 cylinderSpan(
    vec3 origin, vec3 ray, vec3 center, vec3 up,
    float bottom, float top, float radius
) {
    vec3 from = origin - center;
    float height = dot(from, up);
    float climb = dot(ray, up);
    vec3 flat0 = from - up * height;
    vec3 flat1 = ray - up * climb;
    float a = dot(flat1, flat1) + 1e-7;
    float b = dot(flat0, flat1);
    float room = b * b - a * (dot(flat0, flat0) - radius * radius);
    if (room <= 0.0) return vec2(0.0);
    climb = abs(climb) < 1e-5 ? 1e-5 : climb;
    float low = (bottom - height) / climb;
    float high = (top - height) / climb;
    return vec2(
        max(max((-b - sqrt(room)) / a, min(low, high)), 0.0),
        min((-b + sqrt(room)) / a, max(low, high)));
}

// Spalanie nigdy nie jest równe: cały płomień drży kilkanaście razy na
// sekundę, a z nim światło, które rzuca.
float flicker() {
    vec3 moment = vec3(scene.clock * 1.9, 0.31, 0.67);
    return 0.78 + 0.44 * textureLod(noiseVolume, moment, 0.0).r;
}

// Światło płomienia padające na punkt p w układzie rakiety. Świeci cały
// gorący rdzeń, a gdy dosięga gruntu, także miejsce uderzenia.
vec3 engineLight(vec3 p) {
    float reach = min(ship.plumeLength * 0.4, max(ship.plumeHeight, 0.0));
    p.y += clamp(-p.y, 0.0, reach);
    float size = ship.plumeExit * ship.plumeExit;
    return vec3(ship.fireRed, ship.fireGreen, ship.fireBlue) * ship.flame * flicker()
        * 1000.0 * size
        / (40.0 * size + dot(p, p));
}

// Odległość wzdłuż promienia do płaszczyzny ekranu przechodzącej przez
// rakietę. Z daleka rakiety nie widać, więc wszystko jest za nią.
float rocketPlane(vec3 ray) {
    if (length(ship.rocket) > ROCKET_VISIBLE) return 0.0;
    vec3 forward = cross(scene.up, scene.right);
    vec3 fromBase = toRocket(ship.rocket);
    vec3 fromMiddle = fromBase - vec3(0.0, ship.tankLength * 0.5, 0.0);
    float depth = -dot(fromMiddle, toRocket(forward));
    return max(depth, 0.0) / dot(ray, forward);
}
