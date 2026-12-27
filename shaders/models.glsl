// Siatki trójkątów. ModelVertex to bajty z bryla.py, a ModelInstance to
// Instance w ModelList.cs.

struct ModelVertex {
    vec3 point;
    uint normal;        // ośmiościan, dwie liczby ze znakiem
    uvec2 place;        // metry lub metry i UV, patrz surfacePlace
    // Barwa bez mapy KPBR: pierwiastki RGB, w A ile nieba widać.
    uint color;
    uint material;      // numer materiału i podział na płyty, dm
};

// KMDL 2 i czasze mają dwa floaty. KMDL 3 dzieli każde słowo
// na miejsce ze znakiem w 1/4096 m i UV w jednostkach 1/16383.
vec4 surfacePlace(ModelVertex vertex) {
    if ((vertex.material & 0x80000000u) == 0u)
        return vec4(uintBitsToFloat(vertex.place), -1.0, -1.0);
    vec2 place = vec2(ivec2(vertex.place) >> 14) / 4096.0;
    vec2 uv = vec2(vertex.place & 16383u) / 16383.0;
    return vec4(place, uv);
}

struct ModelInstance {
    vec3 place;         // względem kamery, m
    float scale;
    vec4 rotation;
    vec3 tint;
    float heat;         // K
    float marked;
    float seed;
    float own;
    float pivot;        // poniżej tej wysokości odchyla się dysza, m
    vec2 swivel;        // o ile idzie w bok na metr w dół
    float twist;        // to samo w koło, na metr od osi
    float slope;        // o ile wyżej jest zawias na metr od kadłuba
};

layout(set = 0, binding = 19, std430) readonly buffer ModelVertices {
    ModelVertex vertices[];
};

layout(set = 0, binding = 20, std430) readonly buffer ModelsNow {
    vec4 shadowSpheres[3];      // środek względem kamery i promień
    ivec4 mappedRange;          // wystąpienia KPBR w [x, y)
    vec4 reserved[12];          // nagłówek ma 256 bajtów
    ModelInstance instances[];
};

vec3 turned(vec4 rotation, vec3 v) {
    vec3 axis = rotation.xyz;
    return v + 2.0 * cross(axis, cross(axis, v) + rotation.w * v);
}

// Punkt modelu po wychyleniu dysz albo lotki. Przy tak małych kątach ukos wygląda jak
// obrót każdej dyszy wokół jej własnego przegubu.
vec3 swivelled(ModelInstance model, vec3 point) {
    float below =
        min(point.y - model.pivot - model.slope * point.z, 0.0);
    point.xz += below
        * (model.swivel + model.twist * vec2(point.z, -point.x));
    return point;
}

vec3 unpackNormal(uint bits) {
    vec2 flat2 = unpackSnorm2x16(bits);
    vec3 n = vec3(flat2, 1.0 - abs(flat2.x) - abs(flat2.y));
    float inside = max(-n.z, 0.0);
    n.xy -= vec2(n.x >= 0.0 ? inside : -inside, n.y >= 0.0 ? inside : -inside);
    return normalize(n);
}

// Wąska mapa głazów nadal obejmuje wysokie budynki wzdłuż
// kierunku światła. ModelList zmniejsza tylko pole widzenia.
float shadowDepthScale(int map) {
    return map == 2 ? shadowSpheres[map].w / 150.0 : 1.0;
}

// Punkt na mapie cieni numer map: xy na obrazie -1..1, z odległość od strony
// gwiazdy 0..1.
vec3 onModelShadow(int map, vec3 p, vec3 toStar) {
    vec4 sphere = shadowSpheres[map];
    vec3 off = (p - sphere.xyz) / max(sphere.w, 1e-3);
    float depth = shadowDepthScale(map);
    return vec3(off * shadowAxes(toStar),
        0.5 - 0.5 * depth * dot(off, toStar));
}
