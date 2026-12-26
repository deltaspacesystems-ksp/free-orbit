// krok gasi do exp(-1/tyle)
const float DECK_LEAKS = 0.16;             // światła pod pełną pokrywą

layout(set = 0, binding = 9) uniform sampler2D cloudShadows;

// Ile światła gwiazdy dociera przez chmury do punktu p względem środka
// ciała. Mapa cieni jest tylko dla najbliższego ciała.
float cloudShadow(int index, vec3 p, float altitude, float sunHeight) {
    Body body = scene.bodies[index];
    // Przez grubą pokrywę przebija się mało światła, za to z każdej strony.
    if (body.deckDepth > 0.0 && body.ground != GAS)
        return mix(DECK_LEAKS, 1.0, smoothstep(
            body.cloudBottom, body.cloudTop, altitude));
    if (index < scene.bodyCount - 1
        || body.cloudExtinction <= 0.0
        || sunHeight <= -0.05
        || altitude >= body.cloudTop
    ) return 1.0;
    vec2 place = (p - body.up * body.radius) * shadowAxes(body.toStar);
    vec2 onMap = place / (abs(place) + shadowScale(body));
    float light = textureLod(
        cloudShadows, vec2(onMap.x, -onMap.y) * 0.5 + 0.5, 0.0).r;
    // Im wyżej w warstwie, tym mniej chmur nad punktem.
    float above = smoothstep(body.cloudBottom, body.cloudTop, altitude);
    return mix(light, 1.0, above);
}
