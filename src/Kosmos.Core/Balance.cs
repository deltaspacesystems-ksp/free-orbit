namespace Kosmos;

/// <summary>
/// Rozkład masy rakiety: gdzie leży jej środek i jak trudno ją obrócić.
/// Zmienia się w locie, bo paliwa ubywa od góry zbiornika.
/// </summary>
/// <param name="Center">Środek masy, m od podstawy.</param>
/// <param name="Pitch">
/// Moment bezwładności przy pochylaniu i odchylaniu, kg·m².
/// </param>
/// <param name="Roll">
/// Moment bezwładności przy obrocie wokół osi kadłuba, kg·m².
/// </param>
readonly record struct Balance(double Center, double Pitch, double Roll)
{
    /// <summary>Rozkład masy rakiety z taką ilością paliwa w kg.</summary>
    // shortcut: pusta rakieta i paliwo to jednorodne walce; liczyć z części,
    // gdy dojdą.
    public static Balance Of(Rocket rocket, double fuel)
    {
        RocketLook look = rocket.Look;
        double radius = look.Radius;
        double column = rocket.FuelMass > 0
            ? rocket.FuelLength * fuel / rocket.FuelMass : 0;
        double dryCenter = rocket.DryCenter * look.Length;
        double fuelCenter = rocket.FuelBottom + column / 2;
        double mass = rocket.DryMass + fuel;
        double center =
            (rocket.DryMass * dryCenter + fuel * fuelCenter) / mass;

        // Walec wokół własnego środka, przesunięty do wspólnego (Steiner).
        double Turned(double part, double length, double at) => part
            * ((3 * radius * radius + length * length) / 12
                + (at - center) * (at - center));
        return new(
            center,
            Turned(rocket.DryMass, look.Length, dryCenter)
                + Turned(fuel, column, fuelCenter),
            mass * radius * radius / 2);
    }
}
