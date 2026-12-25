// Dane jednej klatki. Kolejność pól musi się zgadzać z SceneData.cs.

const int MAX_BODIES = 16;      // jak Content.MaxBodies
const float NEVER = 1e30;       // odległość czegoś, czego nie ma

// Rodzaje ciał, jak BodyKind w SceneData.cs.
const int PLAIN = 0;
const int STAR = 1;
const int WITH_LAUNCH_PAD = 2;

struct Body {
    vec3 up;                // kierunek od środka ciała do kamery
    float altitude;         // kamery nad gruntem, m
    float radius;           // m
    float atmosphereTop;    // m, 0 = próżnia
    float scaleHeight;      // m
    int kind;
    vec3 scatter;           // rozpraszanie RGB, 1/m
    float haze;             // 1/m
    float cloudBottom;      // m
    float cloudTop;         // m
    float cloudCoverage;    // 0..1
    float cloudExtinction;  // 1/m, 0 = bez chmur
    vec3 toStar;            // kierunek do gwiazdy
    float windAngle;        // o ile radianów wiatr przesunął chmury
    vec3 lowland;
    float seed;
    vec3 highland;
    float landBias;         // przewaga lądu
    vec3 shallowWater;
    float iceFrom;          // od jakiego sinusa szerokości leży lód
    vec3 deepWater;
    float ozone;            // 1 = tyle co na Ziemi
    vec3 ice;
    float cirrus;           // wysokie chmury lodowe, 0..1
    vec3 meridian;          // dokąd patrzy południk 0 na równiku
    float highestGround;    // m
    vec3 pole;              // kierunek do bieguna północnego
    int map;                // numer map powierzchni, -1 = wymyślona
    vec3 anchor;            // kamera w układzie ciała, modulo DETAIL_PERIOD
    float lowestGround;     // m, dla wartości 0 z mapy wysokości
    vec3 pad;               // platforma startowa względem kamery, m
    float groundRange;      // o ile m wyżej jest wartość 1
    float cloudBands;       // 0..1
    float hasLights;        // 1 = są nocne światła miast
    float forecast;         // pogoda wokół platformy, jak Forecast.cs; 0 = brak
    float weatherAge;       // h, chmury zmieniają się z czasem
};

layout(set = 0, binding = 0) uniform Scene {
    vec3 right;             // kamera: w prawo i w górę ekranu
    float tanX;             // tangens połowy kąta widzenia
    vec3 up;
    float tanY;
    vec3 rocket;            // kamera względem podstawy rakiety, m
    float flame;            // ciąg 0..1
    vec4 rotation;          // kwaternion: układ rakiety -> świat
    vec3 starColor;
    float starAngle;        // promień kątowy gwiazdy, rad
    vec3 paint;             // kolor kadłuba
    float hullRadius;       // m
    vec3 accent;            // kolor nosa i stateczników
    float finSpan;          // wysięg stateczników, m; 0 = brak
    float tankLength;       // m
    float noseLength;       // m
    float wingSpan;         // m, 0 = bez skrzydeł
    float wingChord;        // m
    float crashAge;         // s od rozbicia, -1 = rakieta cała
    float clock;            // s, do animacji
    float pixelAngle;       // kąt widzenia piksela, rad
    int cloudSteps;         // próbki na promień w chmurach
    vec3 pastRight;         // kamera w poprzedniej klatce
    int bodyCount;
    vec3 pastUp;
    int smokeCount;         // węzły smugi dymu
    vec3 moved;             // przesunięcie kamery od poprzedniej klatki, m
    float plumeExit;        // promień wylotu dyszy, m
    vec3 smokeAnchor;       // kamera względem początku smugi, m
    float plumeRadius;      // promień strumienia po rozprężeniu, m
    float plumeCell;        // odstęp diamentów uderzeniowych, m
    float plumeCore;        // długość gorącego rdzenia, m
    float plumeSpread;      // tangens kąta rozchodzenia się gazu
    float plumeShock;       // siła diamentów 0..1
    float plumeBurning;     // dopalanie w tlenie z powietrza 0..1
    float plumeHeight;      // wysokość dyszy nad gruntem, m
    float skin;             // temperatura poszycia, K
    float plasma;           // jasność rozżarzonego powietrza, 0 = brak
    vec3 airFlow;           // dokąd powietrze opływa rakietę, w jej układzie
    float thinAir;          // 0 = gęsta plazma, 1 = rzadka
    Body bodies[MAX_BODIES];    // od najdalszego do najbliższego
} scene;

// Kierunek patrzenia przez punkt ekranu -1..1, y w górę.
vec3 cameraRay(vec2 ndc) {
    vec3 forward = cross(scene.up, scene.right);
    return normalize(
        forward
        + ndc.x * scene.tanX * scene.right
        + ndc.y * scene.tanY * scene.up);
}

// Po tylu metrach powtarzają się drobne wzory gruntu. Kamera względem tego
// powtórzenia jest małą liczbą, więc float widzi na planecie milimetry.
const float DETAIL_PERIOD = 24000.0;        // jak w SceneData.cs

// Kierunek ze świata w układzie ciała: +Y to południk 0, +X wschód,
// a -Z biegun północny.
vec3 toBody(Body body, vec3 v) {
    return vec3(
        dot(v, cross(body.pole, body.meridian)),
        dot(v, body.meridian),
        -dot(v, body.pole));
}

vec3 fromBody(Body body, vec3 v) {
    return v.x * cross(body.pole, body.meridian)
        + v.y * body.meridian - v.z * body.pole;
}

// Wysokość nad poziomem morza na promieniu, bez odejmowania wielkich liczb.
float altitudeAt(Body body, vec3 ray, float at) {
    float toCenter = body.radius + body.altitude;
    float change = body.altitude * (body.altitude + 2.0 * body.radius)
        + at * (at + 2.0 * toCenter * dot(ray, body.up));
    float reached = sqrt(body.radius * body.radius + change);
    return change / (reached + body.radius);
}

// Przecięcie promienia z kulą większą od ciała o above metrów.
bool hitSphere(
    Body body, float above, vec3 ray, out float entry, out float leave
) {
    float radius = body.radius + above;
    float altitude = body.altitude - above;
    float toCenter = radius + altitude;
    float slope = dot(ray, body.up);
    float b = toCenter * slope;
    float c = altitude * (altitude + 2.0 * radius);

    // Blisko liczy się wysokość, a z daleka odchylenie od osi: w każdym
    // z tych wariantów float gubi co innego.
    vec3 offAxis = (body.up - ray * slope) * toCenter;
    float discriminant = altitude > 10.0 * radius
        ? radius * radius - dot(offAxis, offAxis)
        : b * b - c;
    if (discriminant < 0.0) return false;

    // Wzór bez odejmowania bliskich liczb.
    float root = sqrt(discriminant);
    float q = b > 0.0 ? -b - root : -b + root;
    entry = min(c / q, q);
    leave = max(c / q, q);
    return true;
}
