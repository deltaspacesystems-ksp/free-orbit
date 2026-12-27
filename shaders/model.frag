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
layout(location = 4) in vec4 inPlace;
layout(location = 5) in vec4 inColor;
layout(location = 6) in vec3 inStar;
layout(location = 7) in vec3 inSky;
layout(location = 8) in vec3 inGround;
layout(location = 9) flat in uvec3 inKind;
layout(location = 10) flat in vec4 inExtra;
layout(location = 11) flat in vec4 inTurn;

layout(location = 0) out vec4 outColor;     // światło i krycie
layout(location = 1) out vec2 outInfo;      // odległość, m, i podświetlenie

layout(set = 0, binding = 28) uniform sampler2DArray partMap;

// Kierunki rosnących U i V, również dla odbitych wysp i skosów.
// Zerowe pole UV zostawia normalną z siatki.
vec3 mappedNormal(vec3 n, vec2 xy) {
    vec3 dx = dFdx(inPoint), dy = dFdy(inPoint);
    vec2 u = dFdx(inPlace.zw), v = dFdy(inPlace.zw);
    float hand = sign(u.x * v.y - u.y * v.x);
    vec3 t = (dx * v.y - dy * u.y) * hand;
    t -= n * dot(t, n);
    float len = dot(t, t);
    if (len < 1e-24) return n;
    t *= inversesqrt(len);
    vec3 b = cross(n, t);
    b *= sign(dot(b, dy * u.x - dx * v.x)) * hand;
    float z = sqrt(max(1.0 - dot(xy, xy), 1e-5));
    return normalize(t * xy.x + b * xy.y + n * z);
}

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
vec3 surroundings(vec3 way, vec3 up, vec3 toStar, float rough) {
    float height = dot(way, up);
    float soft = 0.015 + 0.6 * rough;
    float sharp = 1.0 - smoothstep(0.1, 0.5, rough);
    vec3 above = inSky * mix(1.7, 0.62, smoothstep(0.0, 0.7, height));
    // Poświata wokół słońca i jaśniejsze smugi chmur.
    above *= 1.0 + 1.4 * pow(max(dot(way, toStar), 0.0), 6.0);
    vec3 below = inGround * mix(0.75, 1.1, smoothstep(0.0, -0.8, height));
    if (sharp > 0.0) {
        float patches = noise(vec3(way.xz * 3.0, way.y * 9.0)) - 0.5;
        above *= 1.0 + 0.45 * sharp * patches;
        below *= 1.0 + 0.9 * sharp * patches;
    }
    return mix(below, above, smoothstep(-soft, soft, height));
}

// Odchylenie normalnej przez rzeźbę powierzchni. slope to nachylenie w m/m
// wzdłuż obu osi place, a kierunki tych osi wychodzą z pochodnych ekranu.
vec3 reliefTilt(vec3 plain, vec2 slope) {
    vec3 alongX = dFdx(inPoint), alongY = dFdy(inPoint);
    vec3 first = cross(alongY, plain), second = cross(plain, alongX);
    float area = dot(alongX, first);
    vec2 rise = vec2(
        dot(slope, dFdx(inPlace.xy)), dot(slope, dFdy(inPlace.xy)));
    vec3 tilt = (first * rise.x + second * rise.y)
        * sign(area) / max(abs(area), 1e-12);
    return tilt * min(1.0, 1.2 / max(length(tilt), 1e-4));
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

    float open = clamp(inColor.a, 0.0, 1.0);
    Material m;
    vec3 normal;
    if ((inKind.z & 256u) != 0u) {
        vec4 base = texture(partMap, vec3(inPlace.zw, 0.0));
        vec4 detail = texture(partMap, vec3(inPlace.zw, 1.0));
        m = basic(base.rgb * base.rgb * inColor.rgb, base.a, detail.b);
        normal = mappedNormal(plain, detail.rg * 2.0 - 1.0);
        open = detail.a;
    } else {
        m = materialAt(
            inKind.x, max(inColor.rgb, 0.0), inLocal, inPlace.xy,
            vec2(inKind.yz) * 0.1,
            pixel, inExtra.z, night);
        // Karby blachy biegną w górę ściany, więc przechylają ją w bok.
        vec3 bend = inKind.x == CORRUGATED
            ? normalize(cross(vec3(0.0, 1.0, 0.0), inLocalNormal) + 1e-5)
                * m.bend.x
            : m.bend;
        normal = normalize(
            plain + turned(inTurn, bend) - reliefTilt(plain, m.slope));
    }
    float nv = max(-dot(ray, normal), 0.02);
    // Mocno zakrzywiona powierzchnia mieści w pikselu wiele kierunków.
    vec3 spread = fwidth(normal);
    float rough = clamp(
        sqrt(m.rough * m.rough + min(dot(spread, spread), 0.2)), 0.045, 1.0);

    float facing = dot(plain, toStar);
    float lit = facing > 0.0 ? modelLight(inPoint, plain, toStar) : 0.0;
    float nl = max(dot(normal, toStar), 0.0) * smoothstep(0.0, 0.1, facing);
    vec3 star = inStar * lit * nl;

    // W zakamarkach zbiera się brud, którego deszcz nie zmyje.
    float tucked = 1.0 - smoothstep(0.25, 0.75, open);
    m.color *= 1.0 - 0.3 * tucked;
    m.coat *= 1.0 - tucked;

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
        * surroundings(mirrored, up, toStar, rough);

    // Bezbarwny lakier: druga, gładka warstwa nad właściwym materiałem.
    if (m.coat > 0.0) {
        float smoothness = clamp(
            sqrt(0.012 + min(dot(spread, spread), 0.2)), 0.045, 1.0);
        float share = m.coat * mirrorShare(vec3(0.04), smoothness, nv).x;
        light = light * (1.0 - share)
            + m.coat * min(star * (0.04 + 0.96 * pow(
                1.0 - clamp(dot(halfway, toStar), 0.0, 1.0), 5.0))
                * sparkle(nh, max(nl, 1e-3), nv, smoothness),
                vec3(BRIGHTEST_SHINE))
            + share * mirrorOpen
                * surroundings(mirrored, up, toStar, smoothness);
    }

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
