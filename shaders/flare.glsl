// Odblask gwiazdy w obiektywie: poświata, promienie od listków przysłony,
// tęczowy pierścień i duszki po drugiej stronie środka obrazu. Znika, gdy
// coś gwiazdę zasłania.

const float DISC = 900.0;       // jasność tarczy, jak w stars.glsl

// Kierunek do gwiazdy na ekranie, -1..1; z <= 0 to za kamerą.
vec3 starOnScreen() {
    vec3 star = vec3(0.0, 0.0, 1.0);
    for (int i = 0; i < scene.bodyCount; i++)
        if (scene.bodies[i].kind == STAR) star = -scene.bodies[i].up;
    float depth = dot(star, cross(scene.up, scene.right));
    return vec3(
        dot(star, scene.right) / scene.tanX,
        dot(star, scene.up) / scene.tanY, depth)
        / vec3(max(depth, 1e-3), max(depth, 1e-3), 1.0);
}

// Światło tarczy, które dociera do obiektywu, 1 = pełne.
vec3 visibleStar(vec2 star) {
    vec2 size = vec2(textureSize(sceneColor, 0));
    float disc = scene.starAngle / scene.tanY * 0.6;
    vec3 sum = vec3(0.0);
    for (int i = 0; i < 5; i++) {
        vec2 off = i == 0 ? vec2(0.0)
            : disc * vec2(cos(float(i) * 1.571), sin(float(i) * 1.571));
        vec2 at = star + off * vec2(scene.tanY / scene.tanX, 1.0);
        if (max(abs(at.x), abs(at.y)) > 1.0) continue;
        sum += sceneAt(placeIn(at, pass.sceneUsed, size));
    }
    return min(sum / (5.0 * DISC), vec3(1.0));
}

// Sześciokątna plamka o rozmytym brzegu.
float ghost(vec2 p, vec2 center, float size) {
    vec2 q = abs(p - center);
    float edge = max(q.x * 0.866 + q.y * 0.5, q.y) / size;
    return smoothstep(1.0, 0.86, edge) * (0.35 + 0.65 * edge * edge);
}

vec3 lensFlare() {
    vec3 star = starOnScreen();
    if (star.z <= 0.0 || max(abs(star.x), abs(star.y)) > 1.0)
        return vec3(0.0);
    vec3 light = visibleStar(star.xy);
    float strength = dot(light, vec3(0.333));
    if (strength < 1e-4) return vec3(0.0);
    // Słabe słońce za mgłą też ma poświatę, więc jasność rośnie wolno.
    light *= pow(strength, -0.45);

    vec2 wide = vec2(scene.tanX / scene.tanY, 1.0);
    vec2 p = ndc * wide;
    vec2 s = star.xy * wide;
    vec2 off = p - s;
    float far = length(off);
    float turn = atan(off.y, off.x);

    vec3 sum = vec3(1.0, 0.86, 0.66) * (
        0.022 / (far * far + 0.0012) * smoothstep(1.5, 0.0, far)
        + 0.22 * exp(-far * 3.0));
    // Przysłona o sześciu listkach daje sześć ostrych promieni.
    float blades = pow(abs(cos(turn * 3.0 + 0.35)), 90.0);
    float fine = 0.55 + 0.45 * sin(turn * 23.0) * sin(turn * 37.0 + 1.0);
    float rays = blades * exp(-far * 4.2)
        + 0.30 * pow(fine, 4.0) * exp(-far * 8.0);
    sum += vec3(1.0, 0.90, 0.74) * rays * 2.8;
    sum += vec3(0.55, 0.75, 1.0) * 0.20
        * exp(-abs(off.y) * 130.0) * exp(-abs(off.x) * 1.5);

    // Rozszczepiony pierścień: czerwień na zewnątrz.
    vec3 ring = (vec3(far) - vec3(0.62, 0.595, 0.57)) / 0.022;
    sum += 0.05 * exp(-ring * ring);

    sum += vec3(0.20, 0.50, 0.62) * 0.050 * ghost(p, -0.42 * s, 0.085);
    sum += vec3(0.62, 0.36, 0.16) * 0.040 * ghost(p, -0.78 * s, 0.150);
    sum += vec3(0.26, 0.60, 0.34) * 0.045 * ghost(p, 0.36 * s, 0.040);
    sum += vec3(0.42, 0.30, 0.66) * 0.030 * ghost(p, -1.30 * s, 0.230);
    sum += vec3(0.70, 0.50, 0.28) * 0.060 * ghost(p, -0.18 * s, 0.026);
    return sum * light;
}
