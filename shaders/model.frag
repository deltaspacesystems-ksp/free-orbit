#version 450
#include "common.glsl"
#include "pass.glsl"
#include "noise.glsl"
#include "noisevolume.glsl"
#include "rocketspace.glsl"
#include "shadow.glsl"
#include "models.glsl"
#include "modelshade.glsl"
#include "materials.glsl"

layout(location = 0) in vec3 inPoint;
layout(location = 1) in vec3 inNormal;
layout(location = 2) in vec3 inLocal;
layout(location = 3) in vec3 inLocalNormal;
layout(location = 4) in vec2 inPlace;
layout(location = 5) in vec4 inColor;
layout(location = 6) in vec3 inStar;
layout(location = 7) in vec3 inSky;
layout(location = 8) in vec3 inGround;
layout(location = 9) flat in uvec3 inKind;
layout(location = 10) flat in vec4 inExtra;
layout(location = 11) flat in vec4 inTurn;

layout(location = 0) out vec4 outColor;     // światło i krycie
layout(location = 1) out vec2 outInfo;      // odległość, m, i podświetlenie

const float BRIGHTEST_SHINE = 40.0;

// Część odbitego światła z kierunku half dla mikrofasetek GGX, razem
// z ich wzajemnym zasłanianiem (przybliżenie Hammona).
float sparkle(float nh, float nl, float nv, float rough) {
    float a = rough * rough;
    float d = nh * nh * (a * a - 1.0) + 1.0;
    float hidden = 0.5 / max(
        mix(2.0 * nl * nv, nl + nv, a), 1e-3);
    return a * a / (PI * d * d) * hidden;
}

// Dopasowanie Karisa do całki z odbicia otoczenia.
vec3 mirrorShare(vec3 f0, float rough, float nv) {
    vec4 r = rough * vec4(-1.0, -0.0275, -0.572, 0.022)
        + vec4(1.0, 0.0425, 1.04, -0.04);
    float a004 = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
    vec2 ab = vec2(-1.04, 1.04) * a004 + r.zw;
    return f0 * ab.x + ab.y;
}

// Otoczenie odbijane w metalu: jaśniejszy horyzont, niebo i grunt. Im
// szorstsza powierzchnia, tym łagodniejsze przejścia.
vec3 surroundings(vec3 way, vec3 up, float rough) {
    float height = dot(way, up);
    float soft = 0.03 + 0.6 * rough;
    vec3 above = inSky * mix(1.55, 0.72, smoothstep(0.0, 0.7, height));
    return mix(inGround, above, smoothstep(-soft, soft, height));
}

// Rozgrzany metal, prawo Plancka dla trzech barw.
vec3 heatGlow(float heat) {
    if (heat < 700.0) return vec3(0.0);
    const vec3 wave = vec3(0.61, 0.55, 0.465);      // µm
    return 1.4e6 * exp(-14388.0 / (wave * heat)) / pow(wave, vec3(5.0));
}

void main() {
    vec3 up = scene.bodies[scene.bodyCount - 1].up;
    vec3 toStar = scene.bodies[scene.bodyCount - 1].toStar;
    vec3 ray = normalize(inPoint);
    vec3 plain = normalize(inNormal);
    // Tkanina to jedna warstwa, którą widać z obu stron.
    bool cloth = inKind.x == CANOPY;
    if (cloth && dot(plain, ray) > 0.0) plain = -plain;
    float at = length(inPoint);
    float slant = max(abs(dot(ray, plain)), 0.25);
    float pixel = max(at * scene.pixelAngle / slant, 1e-5);
    float night = 1.0 - smoothstep(-0.12, 0.08, dot(up, toStar));

    Material m = materialAt(
        inKind.x, max(inColor.rgb, 0.0), inLocal, inPlace, vec2(inKind.yz) * 0.1,
        pixel, inExtra.z, night);
    // Karby blachy biegną w górę ściany, więc przechylają ją w bok.
    vec3 bend = inKind.x == CORRUGATED
        ? normalize(cross(vec3(0.0, 1.0, 0.0), inLocalNormal) + 1e-5)
            * m.bend.x
        : m.bend;
    vec3 normal = normalize(plain + turned(inTurn, bend));
    float nv = max(-dot(ray, normal), 0.02);
    // Mocno zakrzywiona powierzchnia mieści w pikselu wiele kierunków.
    vec3 spread = fwidth(normal);
    float rough = clamp(
        sqrt(m.rough * m.rough + min(dot(spread, spread), 0.2)), 0.045, 1.0);

    float facing = dot(plain, toStar);
    float lit = facing > 0.0 ? modelLight(inPoint, plain, toStar) : 0.0;
    float nl = max(dot(normal, toStar), 0.0) * smoothstep(0.0, 0.1, facing);
    vec3 star = inStar * lit * nl;
    // Przy krawędzi trójkąta wartości bywają wyliczone spoza niego, więc
    // zacienienie wychodzi poza 0..1, a z ujemnego nie ma potęgi.
    float open = clamp(inColor.a, 0.0, 1.0);

    vec3 f0 = mix(vec3(0.04), m.color, m.metal);
    vec3 matte = m.color * (1.0 - m.metal);
    vec3 halfway = normalize(toStar - ray);
    vec3 fresnel = f0 + (1.0 - f0)
        * pow(1.0 - clamp(dot(halfway, toStar), 0.0, 1.0), 5.0);
    float nh = max(dot(normal, halfway), 0.0);
    vec3 light = matte / PI * star
        + min(
            fresnel * star * sparkle(nh, max(nl, 1e-3), nv, rough),
            vec3(BRIGHTEST_SHINE));

    // Cienki nylon prześwieca od strony słońca.
    if (cloth && facing < 0.0)
        light += matte / PI * inStar * -facing * 0.45
            * modelLight(inPoint, -plain, toStar);

    float upward = dot(normal, up) * 0.5 + 0.5;
    light += matte * open * mix(inGround, inSky, upward);
    vec3 mirrored = reflect(ray, normal);
    float mirrorOpen = clamp(
        pow(nv + open, exp2(-16.0 * rough - 1.0)) - 1.0 + open, 0.0, 1.0);
    light += mirrorShare(f0, rough, nv) * mirrorOpen
        * surroundings(mirrored, up, rough);

    // Płomień oświetla wszystko dookoła, a własną rakietę tylko od dołu.
    vec3 near = toRocket(ship.rocket + inPoint);
    vec3 fire = engineLight(near);
    vec3 fromFire = toRocket(normal);
    float hot = inExtra.w > 0.5
        ? max(-fromFire.y + 0.15, 0.0) * exp(-max(near.y, 0.0)
            / max(ship.hullRadius, 0.1) * 0.7)
        : max(dot(normalize(vec3(0.0, -2.0, 0.0) - near), fromFire), 0.0);
    light += matte / PI * fire * hot;

    light += m.glow + heatGlow(inExtra.x);
    if (inExtra.w > 0.5 && scene.plasma > 0.0) {
        float front = max(-dot(fromFire, scene.airFlow), 0.0);
        light += min(scene.plasma, 1.5) * vec3(1.0, 0.40, 0.16)
            * (0.10 + 1.2 * front * front) * open;
    }
    outColor = vec4(finite(light), 1.0);
    outInfo = vec2(min(at, 6e4), inExtra.y);
}
