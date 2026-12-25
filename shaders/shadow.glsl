// Mapa cieni chmur widziana od strony gwiazdy: jeden odczyt zamiast marszu
// przez chmury w każdym punkcie gruntu, powietrza i dymu. Środek mapy leży
// pod kamerą, a dokładność maleje z odległością.

const float SHADOW_DETAIL = 12000.0;    // m, w tej odległości spada o połowę

float shadowScale(Body body) {
    return max(SHADOW_DETAIL, body.altitude * 0.6);
}

// Osie mapy, prostopadłe do światła.
mat2x3 shadowAxes(vec3 toStar) {
    vec3 across = normalize(cross(toStar, vec3(0.31, 0.42, 0.85)));
    return mat2x3(across, cross(toStar, across));
}
