// Cień części i budynków z ich map cieni.
layout(set = 0, binding = 22) uniform sampler2D modelShadows[3];

const int SHADOW_TAPS = 16;

// Część światła, która dociera do punktu, na jednej mapie. Tym szerszy
// półcień, im dalej stoi to, co rzuca cień.
float onOneMap(int map, vec3 p, vec3 normal, vec3 toStar) {
    vec4 sphere = shadowSpheres[map];
    if (sphere.w <= 0.0) return 1.0;
    float texel = 1.0 / float(textureSize(modelShadows[map], 0).x);
    // Odsunięcie od powierzchni, żeby nie cieniowała sama siebie.
    float slant = 1.0 - max(dot(normal, toStar), 0.0);
    vec3 spot = onModelShadow(
        map, p + normal * sphere.w * texel * (1.5 + 3.0 * slant), toStar);
    if (max(abs(spot.x), abs(spot.y)) >= 1.0 || spot.z <= 0.0) return 1.0;
    vec2 at = spot.xy * 0.5 + 0.5;
    float scale = shadowDepthScale(map);
    float depth = min(spot.z, 0.99999) - 0.35 * texel * scale;

    // Średnia odległość zasłaniających.
    float blockers = 0.0;
    float gaps = 0.0;
    for (int i = 0; i < 6; i++) {
        float turn = float(i) * 2.399963;
        vec2 off = vec2(cos(turn), sin(turn)) * sqrt(float(i) + 0.5)
            * texel * 1.6;
        float found = textureLod(modelShadows[map], at + off, 0.0).r;
        if (found >= depth) continue;
        blockers += 1.0;
        gaps += spot.z - found;
    }
    float soft = blockers > 0.0
        ? gaps / blockers * scene.starAngle / scale : 0.0;
    float reach = clamp(soft, 1.1 * texel, 6.0 * texel);

    float light = 0.0;
    vec2 size = vec2(1.0 / texel);
    for (int i = 0; i < SHADOW_TAPS; i++) {
        float turn = float(i) * 2.399963;
        vec2 tap = at + vec2(cos(turn), sin(turn))
            * sqrt((float(i) + 0.5) / float(SHADOW_TAPS)) * reach;
        vec4 lit = step(depth, textureGather(modelShadows[map], tap));
        vec2 part = fract(tap * size - 0.5);
        light += mix(
            mix(lit.w, lit.z, part.x), mix(lit.x, lit.y, part.x), part.y);
    }
    return light / float(SHADOW_TAPS);
}

// Cień budynków: z dokładnej mapy, dopóki punkt się na niej mieści.
float buildingLight(vec3 p, vec3 normal, vec3 toStar) {
    vec3 near = onModelShadow(2, p, toStar);
    bool close = shadowSpheres[2].w > 0.0
        && max(abs(near.x), abs(near.y)) < 0.97
        && near.z > 0.01 && near.z < 0.99;
    return onOneMap(close ? 2 : 1, p, normal, toStar);
}

// To samo od statku i od budynków razem; p względem kamery.
float modelLight(vec3 p, vec3 normal, vec3 toStar) {
    return onOneMap(0, p, normal, toStar) * buildingLight(p, normal, toStar);
}
