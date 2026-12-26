// Liczba losowa 0..1 dla węzła siatki.
float hash(ivec3 cell) {
    uvec3 mixed = uvec3(cell) * uvec3(1597334673u, 3812015801u, 2798796415u);
    uint n = (mixed.x ^ mixed.y ^ mixed.z) * 1597334673u;
    n ^= n >> 15;
    n *= 2246822519u;
    n ^= n >> 13;
    return float(n) / 4294967295.0;
}

// Gładki szum 0..1 o fali długości 1.
float noise(vec3 p) {
    ivec3 cell = ivec3(floor(p));
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    #define CORNER(x, y, z) hash(cell + ivec3(x, y, z))
    #define EDGE(y, z) mix(CORNER(0, y, z), CORNER(1, y, z), f.x)
    #define FACE(z) mix(EDGE(0, z), EDGE(1, z), f.y)
    return mix(FACE(0), FACE(1), f.z);
}

// Jedno wyładowanie to kilka błysków tym samym kanałem.
float flicker(float age) {
    if (age < 0.0) return 0.0;
    return exp(-age * 14.0)
        + 0.8 * step(0.12, age) * exp(-(age - 0.12) * 16.0)
        + 0.5 * step(0.31, age) * exp(-(age - 0.31) * 12.0);
}
