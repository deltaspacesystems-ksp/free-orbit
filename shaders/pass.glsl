// Dane przebiegu, jak PassData w Renderer.Targets.cs.
layout(push_constant) uniform Pass {
    vec2 volumeUsed;    // jaka część obrazu jest w użyciu, 0..1
    vec2 previousUsed;  // to samo w poprzedniej klatce
    vec2 sceneUsed;
    float history;      // 0 = poprzednia klatka do niczego się nie nada
    int frameNumber;
    int step;
} pass;

// Miejsce w używanej części obrazu; ndc to -1..1, y w górę. Z dala od jej
// krawędzi, bo dalej leżą śmieci.
vec2 placeIn(vec2 ndc, vec2 used, vec2 size) {
    vec2 place = vec2(ndc.x, -ndc.y) * 0.5 + 0.5;
    vec2 margin = 0.5 / size;
    return clamp(place * used, margin, used - margin);
}
