namespace Kosmos;

/// <summary>
/// Nagrzewanie poszycia w powietrzu. Przy wejściu w atmosferę fala
/// uderzeniowa ściska powietrze i grzeje je do tysięcy stopni; poszycie
/// oddaje to ciepło, świecąc.
/// </summary>
// shortcut: jedna temperatura na cały statek, bez promieniowania samej
// plazmy, które liczy się dopiero powyżej ok. 11 km/s; rozdzielić, gdy dojdą
// części.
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
            * (Stagnation(speed) - skin);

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
            (skin + gained * Stagnation(speed)) / (1 + gained);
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
        double bluntness = noseFirst > 0
            ? double.Lerp(SideBluntness, NoseBluntness, noseFirst)
            : double.Lerp(SideBluntness, BaseBluntness, -noseFirst);
        return SuttonGraves * 2 * AirHeat * speed
            * Math.Sqrt(density / (bluntness * hullRadius));
    }
}
