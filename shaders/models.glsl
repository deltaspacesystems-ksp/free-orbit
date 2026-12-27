// Siatki trójkątów. ModelVertex to bajty z bryla.py, a ModelInstance to
// Instance w ModelList.cs.

struct ModelVertex {
    vec3 point;
    uint normal;        // ośmiościan, dwie liczby ze znakiem
    vec2 place;         // miejsce na powierzchni, m
    uint color;         // pierwiastki barwy, w a ile nieba widać
    uint material;      // numer materiału i podział na płyty, dm
};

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
    vec4 reserved[13];          // nagłówek ma 256 bajtów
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

// Punkt na mapie cieni numer map: xy na obrazie -1..1, z odległość od strony
// gwiazdy 0..1.
vec3 onModelShadow(int map, vec3 p, vec3 toStar) {
    vec4 sphere = shadowSpheres[map];
    vec3 off = (p - sphere.xyz) / max(sphere.w, 1e-3);
    return vec3(off * shadowAxes(toStar), 0.5 - 0.5 * dot(off, toStar));
}
