const float SUN = 20.0;                         // jasność gwiazdy

// Pochłanianie ozonu na Ziemi, 1/m. Bierze zieleń, więc niebo po zachodzie
// jest granatowe, a nie szare.
const vec3 OZONE = vec3(0.65, 1.881, 0.085) * 1e-6;
const float OZONE_LEVEL = 3.2;      // środek warstwy w wysokościach skali
const float OZONE_REACH = 2.0;      // i jej połowa

// Pył i para trzymają się ziemi: w porównaniu z powietrzem ich warstwa jest
// tyle razy niższa i tyle razy gęstsza. Stąd mleczny horyzont i czyste
// niebo nad głową.
const float HAZE_SINKS = 5.0;

// Gęstość zamglenia na wysokości height, w wysokościach skali powietrza.
float hazeAt(float height) { return HAZE_SINKS * exp(-height * HAZE_SINKS); }

// Ile ozonu przecina światło gwiazdy, w metrach najgęstszej warstwy.
float ozoneAlongLight(Body body, float altitude, float sunHeight) {
    float height = body.scaleHeight;
    float layer = OZONE_LEVEL * height;
    float above = clamp(
        (OZONE_LEVEL + OZONE_REACH - altitude / height)
            / (2.0 * OZONE_REACH),
        0.0, 1.0);
    // Światło spod horyzontu przecina warstwę dwa razy.
    float crossed = sunHeight < 0.0 ? 2.0 - above : above;
    float ratio = min(
        (body.radius + altitude) / (body.radius + layer), 1.0);
    float slant = 1.0 - ratio * ratio * (1.0 - sunHeight * sunHeight);
    return body.ozone * OZONE_REACH * height * crossed
        / sqrt(max(slant, 0.002));
}

// Ile gazu o wysokości skali height przecina światło gwiazdy, w tych
// wysokościach: przybliżenie Chapmana. Ujemne, gdy zasłania ją samo ciało.
float airAlongLight(
    Body body, float height, float altitude, float sunHeight
) {
    float x = (body.radius + altitude) / height;
    float horizon = sqrt(PI / 2.0 * x);     // droga ku horyzontowi
    float density = exp(-max(altitude, 0.0) / height);
    float direct =
        density * horizon / ((horizon - 1.0) * abs(sunHeight) + 1.0);

    float depth = direct;
    if (sunHeight < 0.0) {
        // Gwiazda pod horyzontem: promień schodzi do najniższego punktu.
        float lowest = sqrt(max(1.0 - sunHeight * sunHeight, 0.0)) * x;
        float ground = body.radius / height;
        if (lowest < ground) return -1.0;
        depth = 2.0 * sqrt(PI / 2.0 * lowest) * exp(ground - lowest) - direct;
    }
    return depth;
}

// Światło gwiazdy po przejściu przez powietrze na wysokość altitude.
vec3 sunlight(Body body, float altitude, float sunHeight) {
    float height = body.scaleHeight;
    float air = airAlongLight(body, height, altitude, sunHeight);
    if (air < 0.0) return vec3(0.0);
    float haze = airAlongLight(
        body, height / HAZE_SINKS, altitude, sunHeight);
    vec3 absorbed = (body.scatter * air + body.haze * haze) * height
        + OZONE * ozoneAlongLight(body, altitude, sunHeight);
    return scene.starColor * exp(-absorbed);
}

// Światło gwiazd i nocnej poświaty powietrza. Rozjaśnione, bo oko w nocy
// przyzwyczaja się do ciemności, a kamera gry nie.
const vec3 NIGHT_SKY = vec3(0.034, 0.044, 0.070);

// Jak gęsto chmury zakrywają niebo nad kamerą, 0..1. Ustawia to main.
float overcast = 0.0;

// Odczyt z tabeli SkyLight.cs, na jednostkę światła gwiazdy. first to
// początek: 0 światło odbite wiele razy, SKY_WHOLE jasność całego nieba.
const int SKY_WHOLE = SKY_SUNS * SKY_HEIGHTS;
const float SKY_HIGHEST = 60000.0;      // m
const float SKY_LOWEST_SUN = -0.5;      // pierwiastek z sinusa

vec3 skyRow(int start, float x) {
    int left = min(int(x), SKY_SUNS - 2);
    return mix(
        scene.sky[start + left].rgb, scene.sky[start + left + 1].rgb,
        x - float(left));
}

vec3 skyTable(int first, float altitude, float sunHeight) {
    float root = sign(sunHeight) * sqrt(abs(sunHeight));
    float x = clamp((root - SKY_LOWEST_SUN) / (1.0 - SKY_LOWEST_SUN),
        0.0, 1.0) * float(SKY_SUNS - 1);
    float y = sqrt(clamp(altitude / SKY_HIGHEST, 0.0, 1.0))
        * float(SKY_HEIGHTS - 1);
    int low = min(int(y), SKY_HEIGHTS - 2);
    return scene.starColor * mix(
        skyRow(first + low * SKY_SUNS, x),
        skyRow(first + (low + 1) * SKY_SUNS, x), y - float(low));
}

// Średnia jasność czystego nieba. Bez tabeli, czyli na dalekich ciałach,
// wystarcza przybliżenie.
vec3 clearSky(Body body, float sunHeight) {
    if (body.skyKnown > 0.0)
        return SUN * skyTable(SKY_WHOLE, 0.0, sunHeight);
    vec3 scattered = body.dustColor
        * (1.0 - exp(-body.scatter * body.scaleHeight * 2.0));
    // Wysokie powietrze widzi gwiazdę jeszcze chwilę po zachodzie.
    vec3 high = sunlight(body, body.scaleHeight, sunHeight + 0.08);
    float risen = smoothstep(-0.2, 0.2, sunHeight);
    return SUN * high * scattered * mix(0.03, 0.2, risen);
}

// Średnia jasność nieba nad punktem: oświetla cienie i wnętrza chmur.
vec3 skyLight(Body body, float sunHeight) {
    if (body.atmosphereTop <= 0.0) return NIGHT_SKY;
    vec3 light = clearSky(body, sunHeight);
    // Chmury na niebie są białe, więc im ich więcej, tym mniej niebieskie
    // cienie.
    float cloudy = body.cloudExtinction > 0.0 ? body.cloudCoverage : 0.0;
    float gray = dot(light, vec3(0.3, 0.5, 0.2));
    light = mix(light, vec3(gray), max(0.8 * cloudy, 0.9 * overcast));
    return light * (1.0 - 0.2 * overcast) + NIGHT_SKY;
}

// Widoczna część tarczy gwiazdy z punktu p (względem kamery): zaćmienia
// przez inne ciała, z półcieniem.
float eclipse(int self, vec3 p, vec3 toStar) {
    float visible = 1.0;
    float star = scene.starAngle;
    for (int i = 0; i < scene.bodyCount; i++) {
        // Bez kopii całego Body: ta pętla biegnie kilka razy na piksel.
        if (i == self || scene.bodies[i].kind == STAR) continue;
        float radius = scene.bodies[i].radius;
        vec3 toOther = -p
            - scene.bodies[i].up * (radius + scene.bodies[i].altitude);
        float along = dot(toOther, toStar);
        if (along <= 0.0) continue;
        float size = radius / along;
        float apart = length(toOther - toStar * along) / along;
        float covered = min(size * size / (star * star), 1.0);
        visible *= 1.0
            - covered * smoothstep(size + star, abs(size - star), apart);
    }
    return visible;
}

// Rozpraszanie kierunkowe Henyeya-Greensteina; focus to skupienie, a turn
// cosinus kąta skrętu światła.
float henyey(float focus, float turn) {
    float spread = 1.0 + focus * focus - 2.0 * focus * turn;
    return (1.0 - focus * focus) / (4.0 * PI * pow(spread, 1.5));
}

// Ziarna pyłu rozpraszają głównie w przód, a błękit najwęziej: stąd
// niebieska poświata wokół słońca na rudym niebie. Jak w SkyLight.cs.
vec3 dustGlow(float turn) {
    return 0.5 * (henyey(0.5, turn) + vec3(
        henyey(0.62, turn), henyey(0.75, turn), henyey(0.88, turn)));
}

// Ile rozproszonego światła leci w stronę kamery: samo powietrze.
vec3 airGlow(Body body, float turn) {
    if (body.dustStorm >= 0.0)
        return body.scatter * body.dustColor * dustGlow(turn);
    return body.scatter * 3.0 / (16.0 * PI) * (1.0 + turn * turn);
}

// To samo dla zamglenia: wąski blask wokół gwiazdy i szeroka poświata.
float hazeGlow(Body body, float turn) {
    return body.haze * mix(henyey(0.55, turn), henyey(0.85, turn), 0.35);
}
