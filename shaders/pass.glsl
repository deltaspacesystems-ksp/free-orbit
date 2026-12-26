// Dane przebiegu, jak PassData w Renderer.Targets.cs.
layout(push_constant) uniform Pass {
    vec2 volumeUsed;    // jaka część obrazu jest w użyciu, 0..1
    vec2 previousUsed;  // to samo w poprzedniej klatce
    vec2 sceneUsed;
    vec2 smoothUsed;    // chmury złożone z wielu klatek
    float history;      // 0 = poprzednia klatka do niczego się nie nada
    int frameNumber;
    int step;
    float dazzle;       // siła blasku gwiazdy w obiektywie, 0..1
} pass;

// O ile piksela przesunięte są w tej klatce próbki chmur, -0.5..0.5. Ciąg R2
// pokrywa piksel równo po każdej liczbie klatek.
vec2 sampleOffset() {
    return fract(
        vec2(0.75487767, 0.56984029) * float(pass.frameNumber % 1024)) - 0.5;
}

// Miejsce w używanej części obrazu; ndc to -1..1, y w górę. Z dala od jej
// krawędzi, bo dalej leżą śmieci.
// Zero zamiast nieskończoności i nie-liczby, które rozlałyby się na ekranie
// jako biel. Sprawdza bity, bo karty Apple zakładają, że takich wartości nie
// ma, i pomijają zwykłe isnan.
vec3 finite(vec3 light) {
    const uint EXPONENT = 0x7f800000u;
    bvec3 broken = equal(floatBitsToUint(light) & EXPONENT, uvec3(EXPONENT));
    return any(broken) ? vec3(0.0) : light;
}

vec2 placeIn(vec2 ndc, vec2 used, vec2 size) {
    vec2 place = vec2(ndc.x, -ndc.y) * 0.5 + 0.5;
    vec2 margin = 0.5 / size;
    return clamp(place * used, margin, used - margin);
}
