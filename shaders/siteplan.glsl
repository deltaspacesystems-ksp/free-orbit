// Dokładny grunt wokół kosmodromu z sites/*.plan, wczytany przez
// SitePlan.cs: rgb barwa, a grunt (0 woda, 0.5 goły ląd, 1 las).
layout(set = 0, binding = 27) uniform sampler2DArray sitePlans;

const float PLAN_HALF = 26000.0;        // m, połowa boku

// Plan w miejscu podanym względem platformy, na wschód i na północ w m.
vec4 planAt(vec2 place, float pixel) {
    float side = float(textureSize(sitePlans, 0).x);
    float level = log2(max(pixel * side / (2.0 * PLAN_HALF), 1.0));
    vec2 at = vec2(place.x, -place.y) / PLAN_HALF * 0.5 + 0.5;
    return textureLod(sitePlans, vec3(at, scene.plan - 1.0), level);
}

// Pełna ostrość wokół platformy. Wygaszenie po promieniu ukrywa naroża
// i końce kanałów biegnących aż do granicy kwadratowej tekstury.
float planned(vec2 place) {
    if (scene.plan <= 0.0) return 0.0;
    return 1.0 - smoothstep(0.42, 0.99, length(place) / PLAN_HALF);
}
