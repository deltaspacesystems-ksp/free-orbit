// Szum 3D z Noise.cs: r kształt chmur, g strzępy, b gładkie fale (8 na
// krawędź), a dwie drobniejsze oktawy tych fal.
layout(set = 0, binding = 2) uniform sampler3D noiseVolume;

const float WAVES = 8.0;

// Suma coraz drobniejszych fal, około -0.5..0.5; wave (najdłuższa) i pixel
// w metrach. Każdy odczyt to trzy oktawy. Fale krótsze niż piksel wygasają,
// żeby nie migotało. Każda kolejna trójka jest 8 razy drobniejsza, więc
// całość powtarza się co wave * WAVES metrów.
float fractalNoise(vec3 p, float wave, int octaves, float pixel) {
    float sum = 0.0;
    float strength = 0.5;
    for (int i = 0; i < octaves; i += 3) {
        float coarse = clamp(wave / pixel * 0.5 - 1.0, 0.0, 1.0);
        if (coarse <= 0.0) break;
        float fine = clamp(wave / pixel * 0.15 - 1.0, 0.0, 1.0);
        vec2 value = textureLod(
            noiseVolume, p / (wave * WAVES) + float(i) * 0.173, 0.0).ba;
        sum += strength
            * (coarse * (value.x - 0.5) + fine * (value.y - 0.5));
        wave *= 0.125;
        strength *= 0.26;
    }
    return sum;
}
