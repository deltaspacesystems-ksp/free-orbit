#version 450
#include "common.glsl"
#include "pass.glsl"
#include "noise.glsl"

layout(set = 0, binding = 7) uniform sampler2D sceneColor;
layout(set = 0, binding = 8) uniform sampler2D glow[2];
layout(set = 0, binding = 21) uniform sampler2D modelImages[2];

layout(location = 0) in vec2 ndc;
layout(location = 0) out vec4 outColor;

const float EXPOSURE = 0.95;

// Balans bieli na poranne słońce, jak w aparacie: chmura w pełnym świetle
// ma być biała, a nie kremowa. Poza powietrzem słońce i tak jest białe.
const vec3 WHITE_BALANCE = vec3(0.95, 1.0, 1.12);

vec3 whiteBalance() {
    Body home = scene.bodies[scene.bodyCount - 1];
    if (home.ozone <= 0.0) return vec3(1.0);
    return mix(vec3(1.0), WHITE_BALANCE,
        exp(-max(home.altitude, 0.0) / home.scaleHeight));
}

// Krzywa filmowa przesuwa błękit w stronę liliowego: niebo robi się sprane,
// a cienie chmur pastelowe. To cofa przesunięcie; szarości i ciepłe barwy
// zostają, jakie były.
const float TRUE_BLUE = 0.10;
const float GLOW = 0.07;        // jaka część światła rozlewa się w poświatę

vec3 sceneAt(vec2 place) { return texture(sceneColor, place).rgb; }

#include "flare.glsl"

// Obraz powiększony z niższej rozdzielczości, z odzyskaną ostrością.
vec3 sharpScene() {
    vec2 size = vec2(textureSize(sceneColor, 0));
    vec2 place = placeIn(ndc, pass.sceneUsed, size);
    vec3 center = sceneAt(place);
    if (pass.sceneUsed.x > 0.99) return center;

    vec2 pixel = 1.0 / size;
    vec3 left = sceneAt(place - vec2(pixel.x, 0.0));
    vec3 right = sceneAt(min(place + vec2(pixel.x, 0.0), pass.sceneUsed));
    vec3 above = sceneAt(place - vec2(0.0, pixel.y));
    vec3 below = sceneAt(min(place + vec2(0.0, pixel.y), pass.sceneUsed));
    vec3 lowest = min(center, min(min(left, right), min(above, below)));
    vec3 highest = max(center, max(max(left, right), max(above, below)));
    vec3 average = (left + right + above + below) * 0.25;
    return clamp(center + 0.6 * (center - average), lowest, highest);
}

// Krzywa filmowa ACES w przybliżeniu Stephena Hilla: głębokie cienie, czyste
// biele i mocne kolory. Łagodniejsze krzywe robiły z chmur pastele.
vec3 film(vec3 light) {
    const mat3 toFilm = mat3(
        0.59719, 0.07600, 0.02840,
        0.35458, 0.90834, 0.13383,
        0.04823, 0.01566, 0.83777);
    const mat3 fromFilm = mat3(
        1.60475, -0.10208, -0.00327,
        -0.53108, 1.10813, -0.07276,
        -0.07367, -0.00605, 1.07602);
    vec3 x = toFilm * light;
    vec3 bright = x * (x + 0.0245786) - 0.000090537;
    vec3 whole = x * (0.983729 * x + 0.4329510) + 0.238081;
    return clamp(fromFilm * (bright / whole), 0.0, 1.0);
}

// Obrys części pod wskaźnikiem: tam, gdzie obok siebie leżą piksele
// zaznaczone i niezaznaczone. Drugi kanał to udział zaznaczonej części.
const vec3 OUTLINE = vec3(1.0, 0.62, 0.16);
const float OUTLINE_WIDTH = 1.6;        // piksele

float markedAt(vec2 place) { return texture(modelImages[1], place).y; }

float outline() {
    vec2 size = vec2(textureSize(modelImages[1], 0));
    vec2 place = placeIn(ndc, pass.sceneUsed, size);
    float least = 1.0, most = 0.0;
    for (int i = 0; i < 8; i++) {
        float turn = float(i) * 0.7853982;
        float marked = markedAt(
            place + vec2(cos(turn), sin(turn)) * OUTLINE_WIDTH / size);
        least = min(least, marked);
        most = max(most, marked);
    }
    return smoothstep(0.25, 0.9, most - least);
}

void main() {
    vec2 place = vec2(ndc.x, -ndc.y) * 0.5 + 0.5;
    vec3 light = mix(sharpScene(), texture(glow[0], place).rgb, GLOW)
        + pass.dazzle * lensFlare();
    // Szum zamiast widocznych pasów na niebie.
    float dither = hash(ivec3(gl_FragCoord.xy, 0)) - 0.5;
    light *= whiteBalance() * EXPOSURE;
    light.r = max(light.r - TRUE_BLUE * max(light.b - light.r, 0.0), 0.0);
    vec3 color = film(light);
    color = mix(color, OUTLINE, outline());
    outColor = vec4(color + dither * (0.2 + color) / 255.0, 1.0);
}
