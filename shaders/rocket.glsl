// Wymiary rakiety i jej wybuch. Same części to siatki, patrz model.frag.

const float NOZZLE = 1.3;       // długość w promieniach, jak RocketLook.cs

float rocketLength() {
    return NOZZLE * ship.hullRadius + ship.tankLength + ship.noseLength;
}

// Duża rakieta ma pięć silników, mała jeden.
bool hasCluster() { return false; }

// Ile z piksela (m) zajmuje linia o połowie szerokości halfWidth, odległa
// o gap.
float drawnLine(float gap, float halfWidth, float pixel) {
    return clamp((halfWidth - gap) / max(pixel, 1e-3) + 0.5, 0.0, 1.0)
        * min(2.0 * halfWidth / max(pixel, 1e-3), 1.0);
}

// Kula ognia, a potem dym w miejscu rozbitej rakiety.
vec3 addExplosion(vec3 color, vec3 origin, vec3 ray) {
    float age = ship.crashAge;
    float size = rocketLength() * (0.3 + 1.1 * (1.0 - exp(-age * 2.5)));
    vec3 p = origin + ray * max(-dot(origin, ray), 0.0);
    float puff = exp(-dot(p, p) / (size * size))
        * (0.6 + 0.8 * noise(p * 0.4 + vec3(0.0, -age, 0.0)));
    float smoke = min(puff * 1.2, 1.0) * exp(-age * 0.25);
    vec3 fire = vec3(14.0, 5.0, 1.0) * puff * exp(-age * 1.8);
    return mix(color, vec3(0.05), smoke) + fire;
}
