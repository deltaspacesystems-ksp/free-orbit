const float STARS_PER_CELL = 0.015;

// Gwiazdy tła: po jednej w co którejś komórce siatki kierunków.
vec3 stars(vec3 ray) {
    ivec3 cell = ivec3(floor(ray * 160.0));
    float pick = hash(cell);
    if (pick < 1.0 - STARS_PER_CELL) return vec3(0.0);

    vec3 place = vec3(hash(cell + 91), hash(cell + 47), hash(cell + 13));
    vec3 off = normalize(vec3(cell) + 0.3 + 0.4 * place) - ray;
    float size = scene.pixelAngle * 0.9;
    float glow = exp(-dot(off, off) / (size * size));
    float brightness =
        pow((pick - 1.0 + STARS_PER_CELL) / STARS_PER_CELL, 4.0);
    vec3 warm = vec3(1.0, 0.75, 0.55);
    vec3 cold = vec3(0.65, 0.8, 1.0);
    return mix(warm, cold, hash(cell + 7)) * glow * brightness * 6.0;
}

// Tarcza gwiazdy układu z poświatą na tle behind.
vec3 shadeStar(Body star, vec3 ray, vec3 behind, inout float hit) {
    float toStar = star.radius + star.altitude;
    float disc = max(star.radius / toStar, scene.pixelAngle);
    float angle = length(ray + star.up);
    float cover = smoothstep(
        disc + scene.pixelAngle, disc - scene.pixelAngle, angle);
    if (cover > 0.5) hit = min(hit, toStar);
    float halo = 0.8 * exp(-angle / disc);
    return mix(behind, scene.starColor * 900.0, cover)
        + scene.starColor * halo;
}
