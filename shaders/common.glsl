// Dane jednej klatki. Kolejność pól musi się zgadzać z SceneData.cs.

const int MAX_BODIES = 16;      // jak Content.MaxShown
// Tabela światła nieba, jak w SkyLight.cs.
const float PI = 3.14159265;
const int MAX_MAPPED = 8;       // jak Content.MaxMapped
const int SKY_SUNS = 16;
const int SKY_HEIGHTS = 6;
const float NEVER = 1e30;       // odległość czegoś, czego nie ma

// Rodzaje ciał, jak BodyKind w SceneData.cs.
const int PLAIN = 0;
const int STAR = 1;
const int WITH_LAUNCH_PAD = 2;

// Rodzaje powierzchni, jak GroundKind w Body.cs.
const int ROCK = 0;
const int LUNAR = 3;            // regolit, jak w SceneData
const int LIVING = 1;           // z morzami i roślinami
const int GAS = 2;              // same chmury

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
    vec3 anchor;            // miejsce pod kamerą na kuli o promieniu
                            // ciała, w jego układzie, modulo DETAIL_PERIOD
    float lowestGround;     // m, dla wartości 0 z mapy wysokości
    vec3 pad;               // platforma startowa względem kamery, m
    float groundRange;      // o ile m wyżej jest wartość 1
    float cloudBands;       // 0..1
    float hasLights;        // 1 = są nocne światła miast
    float forecast;         // pogoda wokół platformy, jak Forecast.cs; 0 = brak
    float weatherAge;       // h, chmury zmieniają się z czasem
    float skyKnown;         // 1 = tabela sky opisuje to ciało
    int ground;             // ROCK, LIVING, GAS albo LUNAR
    float ringInner;        // pierścienie, od środka, m
    float ringOuter;        // 0 = brak
    vec3 ringSpot;          // kamera wśród skał, m; jak w RingSpot.cs
    float ringDrift;        // o ile następny rząd skał wyprzedza ten, m
    int ringRow;            // numer rzędu skał, w którym jest kamera
    float ringReach;        // kamera od osi ciała, m
    float ringThickness;    // m
    float ringTurn;         // obrót najwolniejszych skał, rad
    vec3 deckColor;         // barwa pełnej pokrywy chmur
    float deckDepth;        // i jej grubość optyczna, 0 = nie ma jej
    vec3 dustColor;         // ile światła oddaje pył w powietrzu, 1 = całe
    float dustStorm;        // siła burzy pyłowej 0..1, -1 = nie ma pyłu
    float cirrusSouth;      // sinusy szerokości, między którymi są wysokie
    float cirrusNorth;      // chmury lodowe
    float mistAt;           // wysokość oderwanej warstwy mgły, m
    float mistDepth;        // i jej grubość optyczna, 0 = nie ma jej
    vec3 spotAt;            // kierunek wielkiej plamy, jak w toBody
    float spotWidth;        // od środka do skraju wzdłuż równoleżnika, m
    vec3 spotTint;
    float spotHeight;       // i wzdłuż południka, m; 0 = nie ma plamy
    float spotThunder;      // 1 = biją w niej pioruny
    float jet;              // wiatr na równiku planety gazowej, m/s
    float thunderFrom;      // szerokości, między którymi są burze, rad
    float thunderTo;
    float thunderShare;     // jaka część wirów to burze
    float gasContrast;      // jak wyraźne są smugi planety gazowej, 0..1
    float craters;          // rzeźba z relief.glsl, 0 = nie ma jej
    float hills;
    vec3 mapTint;           // przez to mnoży się kolory z mapy
    float padClear;         // promień wyrównanego terenu, m; 0 = brak
    vec3 padAt;             // jego środek, kierunek jak w toBody
    float padLevel;         // i wysokość, m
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
    float plumeExit;        // promień dyszy o polu wszystkich razem, m
    vec3 smokeAnchor;       // kamera względem początku smugi, m
    float fireRed;          // kolor światła płomienia
    float fireGreen;
    float plumeLength;      // długość najdłuższego płomienia, m
    float fireBlue;
    float firstFlow;        // numer pierwszego silnika w bloku Fleet
    float flowCount;        // ile silników pracuje
    float plumeHeight;      // wysokość dyszy nad gruntem, m
    float skin;             // temperatura poszycia, K
    float plasma;           // jasność rozżarzonego powietrza, 0 = brak
    vec3 airFlow;           // dokąd powietrze opływa rakietę, w jej układzie
    float thinAir;          // 0 = gęsta plazma, 1 = rzadka
    float wakePhase;        // ślad: plastry na krok i ułamek kroku
    float builtHalf;        // połowa boku mapy zabudowy, m; 0 = nie ma jej
    float trees;            // 1 = rosną drzewa, 0 = wyłączone
    float plan;             // numer planu z siteplan.glsl od 1, 0 = nie ma
    Body bodies[MAX_BODIES];    // od najdalszego do najbliższego
    vec4 sky[2 * SKY_SUNS * SKY_HEIGHTS];   // z SkyLight.cs
    uvec4 builtUp[32];      // kratki z BuiltArea.cs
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
float altitudeOf(Body body, vec3 fromCamera) {
    float toCenter = body.radius + body.altitude;
    float change = body.altitude * (body.altitude + 2.0 * body.radius)
        + dot(fromCamera, fromCamera)
        + 2.0 * toCenter * dot(fromCamera, body.up);
    float reached = sqrt(body.radius * body.radius + change);
    return change / (reached + body.radius);
}

// To samo miejsce na promieniu od kamery.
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
