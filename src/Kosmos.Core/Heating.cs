namespace Kosmos;

/// <summary>
/// Nagrzewanie poszycia w powietrzu. Przy wejściu w atmosferę fala
/// uderzeniowa ściska powietrze i grzeje je do tysięcy stopni; poszycie
/// oddaje to ciepło, świecąc.
/// </summary>
// shortcut: jedna temperatura na cały statek; rozdzielić, gdy dojdą części.
static class Heating
{
    /// <summary>Temperatura powietrza i poszycia w cieniu, K.</summary>
    public const double Ambient = 250;

    const double SuttonGraves = 1.7415e-4;      // √kg/m, dla powietrza
    const double AirHeat = 1005;                // J/(kg K)
    const double Radiation = 0.85 * 5.670374e-8;    // W/(m² K⁴)
    const double SkinHeat = 12_000;     // J/(m² K), ok. 3 mm stali

    // Promień krzywizny tego, co czoło stawia powietrzu, w promieniach
    // kadłuba. Im bardziej tępe, tym dalej odsuwa gorącą falę.
    const double NoseBluntness = 0.3, SideBluntness = 1, BaseBluntness = 1.8;

    // Powyżej 9 km/s sama plazma świeci tak mocno, że grzeje poszycie.
    // Wzór Taubera i Suttona dla Ziemi; tabela zależy od prędkości, od
    // Slowest co SpeedStep m/s, a wynik jest w W/cm².
    const double PlasmaGlow = 4.736e4, Slowest = 9000, SpeedStep = 500;
    static readonly double[] glowAt =
    [
        1.5, 9.7, 35, 81, 151, 238, 359, 495, 660, 850, 1065, 1313, 1550,
        1780, 2040,
    ];

    /// <summary>
    /// Ciepło w W/m², które wnika w najgorętsze miejsce poszycia; ujemne, gdy
    /// powietrze je chłodzi.
    /// </summary>
    /// <param name="hullRadius">Promień kadłuba, m.</param>
    /// <param name="noseFirst">
    /// Cosinus kąta między nosem a kierunkiem lotu.
    /// </param>
    /// <param name="speed">Prędkość względem powietrza, m/s.</param>
    /// <param name="density">Gęstość powietrza, kg/m³.</param>
    /// <param name="skin">Temperatura poszycia, K.</param>
    public static double Flux(
        double hullRadius,
        double noseFirst,
        double speed,
        double density,
        double skin) =>
        Transfer(hullRadius, noseFirst, speed, density)
            * (Stagnation(speed) - skin)
        + Glow(hullRadius, noseFirst, speed, density);

    /// <summary>Temperatura poszycia po czasie seconds, K.</summary>
    public static double After(
        double hullRadius,
        double noseFirst,
        double speed,
        double density,
        double skin,
        double seconds)
    {
        // Oba kroki są niejawne, więc trzymają się przy dowolnej długości.
        double gained = seconds / SkinHeat
            * Transfer(hullRadius, noseFirst, speed, density);
        double heated =
            (skin + gained * Stagnation(speed)) / (1 + gained)
            + seconds / SkinHeat
                * Glow(hullRadius, noseFirst, speed, density);
        double lost =
            seconds / SkinHeat * Radiation * heated * heated * heated;
        return Math.Max(heated / (1 + lost), Ambient);
    }

    // Temperatura powietrza wyhamowanego do zera.
    static double Stagnation(double speed) =>
        Ambient + speed * speed / (2 * AirHeat);

    // Wzór Suttona i Gravesa, q = k √(ρ/r) v³, przepisany na W/(m² K), żeby
    // rozgrzane poszycie przejmowało mniej ciepła.
    static double Transfer(
        double hullRadius, double noseFirst, double speed, double density)
    {
        return SuttonGraves * 2 * AirHeat * speed
            * Math.Sqrt(density / Curvature(hullRadius, noseFirst));
    }

    // Promień krzywizny czoła, m.
    static double Curvature(double hullRadius, double noseFirst) =>
        hullRadius * (noseFirst > 0
            ? Portable.Lerp(SideBluntness, NoseBluntness, noseFirst)
            : Portable.Lerp(SideBluntness, BaseBluntness, -noseFirst));

    // Światło plazmy, które pada na poszycie, W/m². Tępe czoło, które chroni
    // przed gorącym powietrzem, dostaje go więcej, bo warstwa jest grubsza.
    static double Glow(
        double hullRadius, double noseFirst, double speed, double density)
    {
        if (speed <= Slowest || density <= 0) return 0;
        double at = Math.Min(
            (speed - Slowest) / SpeedStep, glowAt.Length - 1.001);
        int below = (int)at;
        double strength =
            Portable.Lerp(glowAt[below], glowAt[below + 1], at - below);
        double thickness = Math.Min(
            1.072e6 * Portable.Pow(speed, -1.88)
                * Portable.Pow(density, -0.325),
            0.6);
        const double perSquareMeter = 1e4;      // z W/cm²
        return perSquareMeter * PlasmaGlow * strength
            * Portable.Pow(Curvature(hullRadius, noseFirst), thickness)
            * Portable.Pow(density, 1.22);
    }
}
