// Kształt i ruch pojedynczych skał w pierścieniach.

// Skały leżą w kratkach, po najwyżej jednej w każdej. Rzędy kratek krążą
// osobno, patrz RingSpot.cs.
const float ROW = 240.0;            // m, jak w RingSpot.cs
const float ROW_PERIOD = 64.0 * ROW;
const float ROCKS_REACH = 7000.0;   // m, dalej zostaje sam pył
const float DUST_NEAR = 0.12;       // ile pyłu jest tuż przy kamerze

// Skała trafiona promieniem.
struct Rock {
    float at;           // odległość, NEVER = żadna
    vec3 normal;        // w układzie rzędów
    float shade;        // jasność lodu 0..1
};

// Obrót v wokół osi axis o angle radianów.
vec3 spun(vec3 v, vec3 axis, float angle) {
    return v * cos(angle) + cross(axis, v) * sin(angle)
        + axis * dot(axis, v) * (1.0 - cos(angle));
}

// Odległość od powierzchni skały mieszczącej się w kuli o promieniu 1;
// pixel to najdrobniejszy widoczny szczegół.
float rockSurface(vec3 q, float seed, float pixel) {
    vec3 stretch = 1.0 + 0.45 * vec3(
        fract(seed * 7.13), fract(seed * 3.71), fract(seed * 5.37));
    vec3 from = q + seed * 40.0;
    float bumps = 1.5 * fractalNoise(from, 1.7, 3, pixel)
        + 0.45 * fractalNoise(from + 9.0, 0.45, 6, pixel);
    return length(q * stretch) - clamp(0.8 + bumps, 0.3, 1.0);
}

// Dokładny kształt skały: from i ray w jej układzie, w promieniach skały.
bool hitRock(
    vec3 from, vec3 ray, float seed, float pixel, out float at, out vec3 normal
) {
    float middle = -dot(from, ray);
    float room = 1.0 - dot(from, from) + middle * middle;
    if (room <= 0.0) return false;
    float halfway = sqrt(room);
    at = middle - halfway;
    for (int i = 0; i < 20; i++) {
        float off = rockSurface(from + ray * at, seed, pixel);
        if (off < max(0.004, pixel)) {
            vec3 p = from + ray * at;
            float e = max(0.012, pixel);
            #define SLOPE(x, y, z) (vec3(x, y, z) \
                * rockSurface(p + e * vec3(x, y, z), seed, pixel))
            normal = normalize(
                SLOPE(1, -1, -1) + SLOPE(-1, -1, 1)
                + SLOPE(-1, 1, -1) + SLOPE(1, 1, 1));
            return true;
        }
        at += off * 0.6;
        if (at > middle + halfway) return false;
    }
    return false;
}

// Skała w kratce cell, jeśli tam jest. toCorner to róg kratki względem
// kamery.
Rock rockInCell(
    Body body, ivec3 cell, vec3 toCorner, float size, float reach,
    float chance, vec3 ray
) {
    Rock none = Rock(NEVER, vec3(0.0), 0.0);
    #define LUCK(n) hash(cell + ivec3(0, 0, 4096 * (n)))
    float above = body.ringSpot.z + toCorner.z + 0.5 * size;
    float off = 2.0 * above / body.ringThickness;
    if (LUCK(0) > chance * (1.0 - off * off)) return none;

    // Małych jest dużo więcej niż dużych. Daleka skała maleje do zera,
    // więc żadna nie pojawia się nagle.
    float big = LUCK(1);
    float radius = 0.27 * size * (0.12 + 0.88 * big * big * big);
    vec3 room = vec3(LUCK(2), LUCK(3), LUCK(4));
    vec3 center = toCorner + radius + room * (size - 2.0 * radius);
    float away = length(center);
    radius *= 1.0 - smoothstep(0.6 * reach, reach, away);
    float pixel = away * scene.pixelAngle / max(radius, 0.01);
    float past = length(cross(center, ray));
    if (past > radius || away < radius || pixel > 2.0) return none;

    float seed = LUCK(5);
    float height = 2.0 * LUCK(6) - 1.0;
    float around = 2.0 * PI * LUCK(7);
    vec3 axis = vec3(
        sqrt(1.0 - height * height) * vec2(cos(around), sin(around)),
        height);
    float turns = 1.0 + floor(4.0 * LUCK(9));
    float angle = 2.0 * PI * seed + body.ringTurn * turns;
    float at;
    vec3 normal;
    if (!hitRock(
        spun(-center / radius, axis, angle), spun(ray, axis, angle),
        seed, pixel, at, normal)) return none;
    return Rock(
        at * radius, spun(normal, axis, -angle), 0.45 + 0.55 * LUCK(8));
}

// Pierwsza skała w kratkach o boku size na promieniu ray (w układzie
// rzędów) między odległościami start i end.
Rock findRock(
    Body body, vec3 ray, float start, float end, float size, float reach,
    float chance
) {
    const int CELLS = 72;
    int inRow = int(ROW / size + 0.5);
    vec3 camera = vec3(body.ringSpot.xy, body.ringSpot.z);
    vec3 safe = mix(ray, vec3(1e-6), lessThan(abs(ray), vec3(1e-6)));
    end = min(end, reach);
    float at = start;
    for (int i = 0; i < CELLS && at < end; i++) {
        vec3 p = camera + safe * at;
        float row = floor(p.x / ROW);
        float ahead = row * body.ringDrift;
        p.y -= ahead;
        vec3 corner = floor(p / size);
        ivec3 cell = ivec3(corner);
        cell.x += body.ringRow * inRow;
        cell.y &= 64 * inRow - 1;
        // Mniejsze kratki losują z innej puli niż większe.
        cell.z += inRow > 1 ? 2048 : 1024;
        vec3 toCorner = corner * size - camera;
        toCorner.y += ahead;
        Rock rock = rockInCell(
            body, cell, toCorner, size, reach, chance, ray);
        if (rock.at < end) return rock;
        vec3 leave = (toCorner + step(0.0, safe) * size) / safe;
        at = max(min(leave.x, min(leave.y, leave.z)), at) + 0.05;
    }
    return Rock(NEVER, vec3(0.0), 0.0);
}

// Ile światła gwiazdy zostawia ciało w punkcie p od jego środka.
float bodyShadow(Body body, vec3 p) {
    float along = dot(p, body.toStar);
    if (along > 0.0) return 1.0;
    float aside = length(p - body.toStar * along);
    return smoothstep(0.995, 1.005, aside / body.radius);
}

// Światło lodowej skały: gwiazda przygaszona przez pierścień, blask pyłu
// ze wszystkich stron i odbicie od ciała.
vec3 rockLight(Body body, vec3 ray, Rock rock, float depth, vec3 normal) {
    vec3 p = body.up * (body.radius + body.altitude) + ray * rock.at;
    float star = dot(body.toStar, body.pole);
    float above = body.ringSpot.z + dot(ray, body.pole) * rock.at;
    // Ile pierścienia zostało między skałą a gwiazdą.
    float left = clamp(
        0.5 - sign(star) * above / body.ringThickness, 0.0, 1.0);
    float direct = exp(-0.3 * depth * left / max(abs(star), 0.3));
    float lit = bodyShadow(body, p);
    float away = length(p);
    float seen = body.radius * body.radius / (away * away);
    float toBodySide = max(-dot(normal, p) / away, 0.0);
    float dayside = max(dot(p, body.toStar) / away, 0.0);
    float bright = 1.3 * direct * max(dot(normal, body.toStar), 0.0) * lit
        + 0.05 * lit * (0.6 + 0.4 * dot(normal, body.pole) * sign(star))
        + 0.35 * seen * toBodySide * dayside;
    vec3 ice = mix(
        vec3(0.42, 0.36, 0.30), vec3(0.90, 0.84, 0.75), rock.shade);
    return ice * scene.starColor * SUN / PI * bright;
}

// Skały wokół kamery. Oddaje odległość narysowanej albo NEVER.
float drawRingRocks(Body body, vec3 ray, float ground, inout Pixel pixel) {
    float place = (body.ringReach - body.ringInner)
        / (body.ringOuter - body.ringInner);
    float side = 0.5 * body.ringThickness;
    if (abs(body.ringSpot.z) > side + ROCKS_REACH) return NEVER;
    float depth = ringDepth(place, 1e-5);
    if (depth <= 0.0) return NEVER;

    vec3 outward = normalize(body.up - body.pole * dot(body.up, body.pole));
    vec3 forward = cross(body.pole, outward);
    vec3 local = vec3(
        dot(ray, outward), dot(ray, forward), dot(ray, body.pole));
    float lean = abs(local.z) < 1e-6 ? 1e-6 : local.z;
    float first = (-side - body.ringSpot.z) / lean;
    float second = (side - body.ringSpot.z) / lean;
    float start = max(min(first, second), 0.0);
    float end = min(max(first, second), ground);
    if (end <= start) return NEVER;

    float chance = 0.6 * (1.0 - exp(-0.9 * depth));
    Rock rock = findRock(body, local, start, end, ROW, ROCKS_REACH, chance);
    Rock small = findRock(
        body, local, start, min(end, rock.at), ROW / 4.0, 1500.0, chance);
    if (small.at < rock.at) rock = small;
    if (rock.at >= NEVER) return NEVER;

    pixel.hit = rock.at;
    pixel.color = rockLight(body, ray, rock, depth,
        outward * rock.normal.x + forward * rock.normal.y
            + body.pole * rock.normal.z);
    pixel.sky = vec3(0.0);
    return rock.at;
}
