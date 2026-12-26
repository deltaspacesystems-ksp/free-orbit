using System.Text.Json.Serialization;

namespace Kosmos;

/// <summary>Co się pali; od tego zależy kolor i gęstość płomienia.
/// Kolejność jak tabele w plume.glsl.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FlameKind>))]
public enum FlameKind
{
    /// <summary>Nafta i tlen: gęsta, pomarańczowa sadza.</summary>
    Kerosene,
    /// <summary>Wodór i tlen: para wodna, prawie niewidoczna.</summary>
    Hydrogen,
    /// <summary>Paliwo stałe: oślepiający tlenek glinu i dym.</summary>
    Solid,
    /// <summary>Hydrazyna i czterotlenek azotu: blady, czysty gaz.</summary>
    Hypergolic,
    /// <summary>Zjonizowany ksenon: niebieska wiązka.</summary>
    Ion,
}

/// <summary>
/// Kształt strumienia gazów za jedną dyszą, policzony z ciśnień. Przy gruncie
/// jest wąski i pełen diamentów uderzeniowych, a w próżni rozkłada się
/// szeroko.
/// </summary>
/// <param name="Exit">Promień wylotu dyszy, m.</param>
/// <param name="Radius">
/// Promień po rozprężeniu do ciśnienia otoczenia, m.
/// </param>
/// <param name="Cell">Odstęp diamentów uderzeniowych, m.</param>
/// <param name="Length">Długość całego płomienia, m.</param>
/// <param name="Spread">Tangens kąta rozchodzenia się gazu.</param>
/// <param name="Shock">Siła diamentów, 0 do 1.</param>
/// <param name="Burning">Dopalanie w tlenie z powietrza, 0 do 1.</param>
readonly record struct Plume(
    float Exit,
    float Radius,
    float Cell,
    float Length,
    float Spread,
    float Shock,
    float Burning)
{
    const double SeaLevel = 101_325;            // Pa

    // Rzadszego powietrza strumień już nie zauważa.
    const double Vacuum = 60;                   // Pa

    // Gaz z komory: wykładnik adiabaty, ciśnienie w komorze i na wylocie
    // dyszy (Pa) oraz długość płomienia przy gruncie w promieniach wylotu.
    readonly record struct Gas(
        double Gamma, double Chamber, double AtExit, double Reach);

    static Gas GasOf(FlameKind kind) => kind switch
    {
        FlameKind.Hydrogen   => new(1.20, 20e6, 18e3, 26),
        FlameKind.Solid      => new(1.18, 6e6, 70e3, 36),
        FlameKind.Hypergolic => new(1.24, 1e6, 12e3, 16),
        FlameKind.Ion        => new(1.60, 1e5, 1e3, 14),
        _                    => new(1.22, 10e6, 60e3, 42),
    };

    /// <summary>Liczy strumień jednej dyszy na danej wysokości.</summary>
    /// <param name="kind">Paliwo.</param>
    /// <param name="exit">Promień wylotu dyszy, m.</param>
    /// <param name="nozzles">
    /// Ile dysz obok siebie; razem dają dłuższy płomień.
    /// </param>
    /// <param name="body">Ciało, przy którym leci.</param>
    /// <param name="altitude">Wysokość, m.</param>
    public static Plume From(
        FlameKind kind, double exit, int nozzles, Body body, double altitude)
    {
        Gas gas = GasOf(kind);
        double outside = body.AirAt(altitude).Pressure;
        double mach = MachAt(gas, Math.Max(outside, Vacuum));
        double exitMach = MachAt(gas, gas.AtExit);
        double radius = exit * Math.Sqrt(
            AreaRatio(gas.Gamma, mach) / AreaRatio(gas.Gamma, exitMach));
        double cell = 1.2 * radius * Math.Sqrt(mach * mach - 1);

        // Gaz za krawędzią dyszy skręca o różnicę kątów Prandtla-Meyera.
        double turn = Math.Max(
            TurnAngle(gas.Gamma, mach) - TurnAngle(gas.Gamma, exitMach), 0);
        double thin = 1 - Math.Min(outside / (0.1 * SeaLevel), 1);
        double mismatch = Math.Abs(Portable.Log(
            gas.AtExit / Math.Max(outside, Vacuum)));
        double together = Math.Sqrt(nozzles);
        return new(
            (float)exit,
            (float)radius,
            (float)cell,
            (float)(together * Math.Max(gas.Reach * exit, 9 * radius)),
            (float)(0.06 + thin * Portable.Tan(Math.Min(turn, 0.8))),
            (float)(Math.Clamp(mismatch / 0.5, 0, 1) * (1 - thin)),
            (float)Math.Clamp(outside / SeaLevel * 2, 0, 1));
    }

    // Liczba Macha gazu rozprężonego z komory do podanego ciśnienia.
    static double MachAt(Gas gas, double pressure)
    {
        double ratio = Portable.Pow(
            Math.Max(gas.Chamber / pressure, 2),
            (gas.Gamma - 1) / gas.Gamma);
        return Math.Sqrt(Math.Max(2 / (gas.Gamma - 1) * (ratio - 1), 1.1));
    }

    // Przekrój strumienia w stosunku do gardzieli.
    static double AreaRatio(double gamma, double mach)
    {
        double inner =
            2 / (gamma + 1) * (1 + (gamma - 1) / 2 * mach * mach);
        return Portable.Pow(inner, (gamma + 1) / (2 * (gamma - 1))) / mach;
    }

    // Kąt Prandtla-Meyera, rad.
    static double TurnAngle(double gamma, double mach)
    {
        double k = Math.Sqrt((gamma + 1) / (gamma - 1));
        double m = Math.Sqrt(mach * mach - 1);
        return k * Portable.Atan(m / k) - Portable.Atan(m);
    }
}
