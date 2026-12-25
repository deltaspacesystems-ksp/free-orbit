// Rakieta jako funkcja odległości w jej własnym układzie: oś to +Y,
// a skrzydła leżą w płaszczyźnie XY. Wszystko w metrach.

const float NOZZLE = 1.3;       // długość w promieniach, jak RocketLook.cs
const int ROCKET_STEPS = 80;
const float TOUCHING = 0.004;

float rocketLength() {
    return NOZZLE * ship.hullRadius + ship.tankLength + ship.noseLength;
}

// Ścięty stożek od wysokości bottom do top.
float cone(
    vec3 p, float bottom, float top, float bottomRadius, float topRadius
) {
    float halfHeight = (top - bottom) * 0.5;
    vec2 q = vec2(length(p.xz), p.y - (bottom + top) * 0.5);
    vec2 corner = vec2(topRadius, halfHeight);
    vec2 side = vec2(topRadius - bottomRadius, 2.0 * halfHeight);
    float capRadius = q.y < 0.0 ? bottomRadius : topRadius;
    vec2 toCap = vec2(q.x - min(q.x, capRadius), abs(q.y) - halfHeight);
    float along = clamp(dot(corner - q, side) / dot(side, side), 0.0, 1.0);
    vec2 toSide = q - corner + side * along;
    bool inside = toSide.x < 0.0 && toCap.y < 0.0;
    float nearest = min(dot(toCap, toCap), dot(toSide, toSide));
    return (inside ? -1.0 : 1.0) * sqrt(nearest);
}

// Ostrołuk obły na końcu: osłona ładunku o promieniu r od wysokości bottom.
float fairing(vec3 p, float bottom, float r, float size) {
    float blunt = 0.22 * r;
    float base = r - blunt;
    float height = size - blunt;
    float bend = (base * base + height * height) / (2.0 * base);
    vec2 q = vec2(length(p.xz) + bend - base, p.y - bottom);
    return max(length(q) - bend - blunt, -q.y);
}

// Duża rakieta ma pięć silników, mała jeden.
bool hasCluster() { return ship.hullRadius > 2.0; }

float engineDistance(vec3 p) {
    float r = ship.hullRadius;
    if (!hasCluster()) return cone(p, 0.0, 1.4 * r, 0.75 * r, 0.3 * r);
    vec3 outer = vec3(abs(p.x) - 0.45 * r, p.y, abs(p.z) - 0.45 * r);
    return min(
        cone(outer, 0.0, 1.4 * r, 0.3 * r, 0.12 * r),
        cone(p, 0.0, 1.4 * r, 0.3 * r, 0.12 * r));
}

float hullDistance(vec3 p) {
    float r = ship.hullRadius;
    float tank = NOZZLE * r;
    float nose = tank + ship.tankLength;
    float body = min(
        cone(p, tank, nose, r, r), fairing(p, nose, r, ship.noseLength));
    // Osłona przewodów, które biegną wzdłuż zbiorników po zewnętrznej.
    vec2 duct = abs(vec2(p.x, p.z + r)) - vec2(0.09, 0.06) * r;
    float inside = max(tank + 0.3 * r - p.y, p.y - nose + 0.3 * r);
    return min(
        min(body, engineDistance(p)),
        max(max(duct.x, duct.y), inside));
}

// Skrzydła zwężają się ku końcom.
float wingDistance(vec3 p) {
    float r = ship.hullRadius;
    float halfSpan = ship.wingSpan * 0.5;
    float back = (NOZZLE + 0.4) * r;
    float halfChord =
        ship.wingChord * (1.0 - 0.55 * abs(p.x) / halfSpan) * 0.5;
    float outline = max(abs(p.z) - 0.07 * r, abs(p.x) - halfSpan);
    float edge = abs(p.y - back - halfChord) - halfChord;
    return max(outline, edge * 0.8);
}

// Cztery jednakowe stateczniki przy dyszy.
float finDistance(vec3 p) {
    float r = ship.hullRadius;
    float halfFin = ship.finSpan * 0.5;
    vec2 q = abs(p.xz);
    if (q.x < q.y) q = q.yx;
    float thickness = q.y - 0.05 * r;
    float reach = abs(q.x - r - halfFin) - halfFin - 0.1 * r;
    float bottom = 0.9 * r - p.y;
    float slope = (p.y + (q.x - r) * 1.8 - 4.4 * r) * 0.48;
    return max(max(thickness, reach), max(bottom, slope));
}

float rocketDistance(vec3 p) {
    float nearest = hullDistance(p);
    if (ship.wingSpan > 0.0) nearest = min(nearest, wingDistance(p));
    if (ship.finSpan > 0.0) nearest = min(nearest, finDistance(p));
    return nearest;
}

// Gdzie promień trafia w rakietę albo mija ją najbliżej.
struct RocketHit {
    float at;           // m
    float covered;      // jaką część stożka promienia zajmuje rakieta, 0..1
};

// Promień jest stożkiem o rozwarciu width (rad), dzięki czemu krawędzie
// rakiety i jej cienia są gładkie.
RocketHit marchRocket(vec3 origin, vec3 ray, float width) {
    RocketHit hit = RocketHit(0.0, 0.0);
    float middle = rocketLength() * 0.5;
    float widest = max(
        ship.hullRadius * 1.2 + ship.finSpan, ship.wingSpan * 0.5);
    float bounds = length(vec2(middle, widest));
    vec3 fromMiddle = origin - vec3(0.0, middle, 0.0);
    float b = dot(fromMiddle, ray);
    float discriminant =
        b * b - dot(fromMiddle, fromMiddle) + bounds * bounds;
    if (discriminant < 0.0) return hit;

    float at = max(-b - sqrt(discriminant), 0.0);
    float end = -b + sqrt(discriminant);
    for (int i = 0; i < ROCKET_STEPS && at < end; i++) {
        float gap = rocketDistance(origin + ray * at);
        if (gap < TOUCHING) return RocketHit(at, 1.0);
        float covered = 1.0 - gap / max(at * width, 1e-4);
        if (covered > hit.covered) hit = RocketHit(at, covered);
        at += gap;
    }
    return hit;
}

vec3 rocketNormal(vec3 p) {
    vec2 e = vec2(TOUCHING, 0.0);
    return normalize(vec3(
        rocketDistance(p + e.xyy) - rocketDistance(p - e.xyy),
        rocketDistance(p + e.yxy) - rocketDistance(p - e.yxy),
        rocketDistance(p + e.yyx) - rocketDistance(p - e.yyx)));
}

// Ile z piksela (m) zajmuje linia o połowie szerokości halfWidth, odległa
// o gap.
float drawnLine(float gap, float halfWidth, float pixel) {
    return clamp((halfWidth - gap) / max(pixel, 1e-3) + 0.5, 0.0, 1.0)
        * min(2.0 * halfWidth / max(pixel, 1e-3), 1.0);
}

// Z czego jest kadłub w danym miejscu.
struct Coat {
    vec3 color;
    float gloss;        // 0 mat, 1 lakier
};

// shortcut: malowanie jest jedno dla wszystkich rakiet, razem z flagą;
// przenieść do danych, gdy dojdą części.
Coat rocketCoat(vec3 p, float pixel) {
    float r = ship.hullRadius;
    float fromAxis = length(p.xz);
    float tank = NOZZLE * r;
    float nose = tank + ship.tankLength;
    const vec3 dark = vec3(0.028);
    if (p.y < tank + 0.02 * r && fromAxis < 0.98 * r)
        return Coat(vec3(0.05, 0.045, 0.04), 0.5);
    // Stateczniki i skrzydła: ciemna krawędź natarcia, reszta jak kadłub.
    if (fromAxis > 1.08 * r) return Coat(mix(ship.paint, dark, 0.75), 0.3);

    float around = atan(p.x, p.z);          // 0 = brzuch
    float arc = around * r;
    // Zacieki i kurz, a przy silnikach sadza.
    float grime = noise(vec3(p.xz / r * 9.0, p.y / r * 0.7)) * 0.6
        + noise(vec3(p.xz / r * 3.0, p.y / r * 2.0)) * 0.4;
    vec3 color = ship.paint * (0.80 + 0.26 * grime);
    float soot = smoothstep(tank + 3.4 * r, tank + 0.4 * r, p.y);
    color *= 1.0 - 0.45 * soot * (0.4 + 0.6 * grime);

    // Spawy między odcinkami zbiornika i pionowy podział osłony.
    float ring = abs(mod(p.y - tank, 1.3 * r) - 0.65 * r);
    float seams = p.y < nose ? drawnLine(ring, 0.012 * r, pixel) : 0.0;
    if (p.y > nose + 0.15 * r)
        seams = drawnLine(abs(p.x), 0.012 * r, pixel);
    color *= 1.0 - 0.45 * seams;

    // Czarny pas między zbiornikami, a pod nim i u dołu czarne ćwiartki:
    // po nich kamery widzą, jak rakieta się obraca.
    float height = p.y - mix(tank, nose, 0.62);
    float turn = sin(2.0 * around) * 0.5 * r;
    float upper = clamp(0.5 - turn / pixel, 0.0, 1.0)
        * drawnLine(abs(height + 0.8 * r), 0.8 * r, pixel);
    float lower = clamp(0.5 + turn / pixel, 0.0, 1.0)
        * drawnLine(abs(p.y - tank - 1.1 * r), 1.1 * r, pixel);
    float belt = drawnLine(abs(height - 0.25 * r), 0.25 * r, pixel);
    color = mix(
        color, dark * (0.8 + 0.6 * grime), max(belt, max(upper, lower)));
    float band = drawnLine(abs(p.y - nose + 0.16 * r), 0.07 * r, pixel);
    color = mix(color, ship.accent, band);

    // Flaga na brzuchu, z cienką obwódką, bo kadłub też jest biały.
    vec2 flag = abs(vec2(arc, p.y - nose + 1.35 * r)) / r;
    if (flag.x < 0.63 && flag.y < 0.40) color = vec3(0.30);
    if (flag.x < 0.60 && flag.y < 0.37)
        color = p.y > nose - 1.35 * r
            ? vec3(0.78) : vec3(0.60, 0.012, 0.03);
    return Coat(color, 0.8 - 0.5 * soot);
}

// Karbowana blacha w czarnym pasie: drobne pionowe żebra.
vec3 ribbed(vec3 p, vec3 normal, float pixel) {
    float r = ship.hullRadius;
    float tank = NOZZLE * r;
    float height = p.y - mix(tank, tank + ship.tankLength, 0.62);
    if (height < 0.0 || height > 0.5 * r || length(p.xz) > 1.02 * r)
        return normal;
    const float ribs = 72.0;
    float seen = clamp(2.0 - pixel * ribs / r, 0.0, 1.0);
    vec3 aside = normalize(vec3(p.z, 0.0, -p.x));
    float wave = cos(atan(p.x, p.z) * ribs);
    return normalize(normal + aside * wave * 0.45 * seen);
}

// Światło padające na rakietę; kierunki w jej układzie.
struct RocketLight {
    vec3 star;
    vec3 toStar;
    vec3 up;
    vec3 sky;
    vec3 ground;        // odbite od ciała pod spodem
};

// Światło rozgrzanego poszycia, prawo Plancka dla trzech barw. Najgorętsza
// jest strona, którą rakieta uderza w powietrze.
vec3 skinGlow(vec3 p, vec3 normal) {
    if (ship.skin < 700.0) return vec3(0.0);
    float windward = max(-dot(normal, scene.airFlow), 0.0);
    // Nierówne płytki: tu trochę chłodniej, tam trochę cieplej.
    float patchy = noise(p * 2.3) * 0.5 + noise(p * 7.1) * 0.5;
    float heat = ship.skin
        * (0.62 + 0.38 * sqrt(windward)) * (0.95 + 0.1 * patchy);
    const vec3 wave = vec3(0.61, 0.55, 0.465);      // µm
    const float brightness = 1.4e6;
    return brightness * exp(-14388.0 / (wave * heat)) / pow(wave, vec3(5.0));
}

vec3 shadeRocket(vec3 p, vec3 ray, RocketLight light) {
    float pixel = distance(p, toRocket(ship.rocket)) * scene.pixelAngle;
    vec3 normal = rocketNormal(p);
    Coat coat = rocketCoat(p, pixel);
    float facing = max(dot(normal, light.toStar), 0.0);
    if (facing > 0.0) {
        vec3 above = p + normal * 0.03;
        facing *= 1.0
            - marchRocket(above, light.toStar, scene.starAngle).covered;
    }
    vec3 bent = ribbed(p, normal, pixel);
    facing *= clamp(
        dot(bent, light.toStar) / max(dot(normal, light.toStar), 0.05),
        0.0, 1.5);
    float upward = dot(bent, light.up);

    vec3 direct = coat.color / PI * SUN * light.star * facing;
    vec3 sky = coat.color * light.sky * (0.7 + 0.3 * upward);
    vec3 ground = coat.color * light.ground * (0.5 - 0.5 * upward);

    // Lakier odbija niebo i grunt, najmocniej przy brzegu kadłuba.
    vec3 mirrored = reflect(ray, bent);
    float grazing = 1.0 - max(-dot(ray, bent), 0.0);
    float fresnel = coat.gloss * (0.04 + 0.6 * pow(grazing, 5.0));
    vec3 around = mix(
        light.ground, light.sky,
        smoothstep(-0.15, 0.15, dot(mirrored, light.up)));
    float spot = pow(max(dot(mirrored, light.toStar), 0.0), 90.0);
    vec3 shine = fresnel
        * (around + light.star * SUN * facing * 5.0 * spot);

    float fromFlame =
        exp(-max(p.y, 0.0) / ship.hullRadius * 0.9)
        * max(-normal.y + 0.3, 0.0);
    vec3 flame =
        coat.color * vec3(3.0, 1.2, 0.3) * ship.flame * fromFlame;
    return direct + sky + ground + shine + flame + skinGlow(p, normal);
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
