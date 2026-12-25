// Światło pioruna. Gdzie i kiedy uderza, liczy scene.vert, raz na klatkę.

layout(location = 1) flat in vec4 storm;    // jak w scene.vert
layout(location = 2) flat in vec3 strike;

const vec3 LIGHTNING = vec3(0.74, 0.82, 1.0);
const float FLASH_REACH = 1800.0;           // m

// Błysk w punkcie p względem kamery.
vec3 flashLight(vec3 p) {
    if (storm.z <= 0.0) return vec3(0.0);
    vec3 off = p - strike - scene.bodies[scene.bodyCount - 1].up * 900.0;
    float near = FLASH_REACH * FLASH_REACH;
    return LIGHTNING * storm.z * 14.0 * near / (near + dot(off, off));
}

// Zygzak kanału: przesunięcie w bok po down metrach drogi w dół.
float zigzag(float down, float number) {
    float row = storm.w * 97.0 + number * 7.0;
    return 460.0 * (noise(vec3(down / 640.0, row, 0.5)) - 0.5)
        + 130.0 * (noise(vec3(down / 160.0, row, 3.5)) - 0.5)
        + 40.0 * (noise(vec3(down / 42.0, row, 7.5)) - 0.5);
}

// Piorun na tle nieba: kanał i dwie słabsze gałęzie. ground to odległość
// gruntu na tym promieniu.
vec3 boltLight(vec3 ray, float ground) {
    if (storm.z <= 0.0) return vec3(0.0);
    Body body = scene.bodies[scene.bodyCount - 1];
    vec3 away = strike - body.up * dot(strike, body.up);
    float reach = length(away);
    vec3 forward = away / reach;
    float towards = dot(ray, forward);
    float at = reach / max(towards, 1e-3);
    vec3 p = ray * at - strike;
    float down = -dot(p, body.up);
    float side = dot(p, cross(body.up, forward));
    if (towards <= 0.0 || at > ground || down < -400.0
        || down > body.cloudBottom || abs(side) > 2500.0) return vec3(0.0);

    float thick = max(at * scene.pixelAngle * 0.8, 1.2);
    float light = 0.0;
    for (int i = 0; i < 3; i++) {
        float start = i == 0
            ? -400.0
            : body.cloudBottom * (0.1 + 0.25 * float(i));
        if (down < start) continue;
        float slant = i == 0 ? storm.w - 0.5 : i == 1 ? 0.75 : -0.65;
        float path = (down - start) * slant * (i == 0 ? 0.3 : 1.0)
            + zigzag(down, float(i));
        if (i > 0)
            path += zigzag(start, 0.0) - zigzag(start, float(i))
                + (start + 400.0) * (storm.w - 0.5) * 0.3;
        float fading = i == 0
            ? 1.0
            : 0.4 * max(1.0 - (down - start) / 700.0, 0.0);
        float off = (side - path) / thick;
        light += fading
            * (exp(-off * off) + 0.03 / (1.0 + off * off * 0.004));
    }
    return LIGHTNING * storm.z * light * 160.0;
}
