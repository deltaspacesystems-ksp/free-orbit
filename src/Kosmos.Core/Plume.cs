namespace Kosmos;

/// <summary>
/// Kształt strumienia gazów za dyszą, policzony z ciśnień. Przy gruncie jest
/// wąski i pełen diamentów uderzeniowych, a w próżni rozkłada się szeroko.
/// </summary>
/// <param name="Exit">Promień wylotu dyszy, m.</param>
/// <param name="Radius">
/// Promień po rozprężeniu do ciśnienia otoczenia, m.
/// </param>
/// <param name="Cell">Odstęp diamentów uderzeniowych, m.</param>
/// <param name="Core">Długość gorącego rdzenia, m.</param>
/// <param name="Spread">Tangens kąta rozchodzenia się gazu.</param>
/// <param name="Shock">Siła diamentów, 0 do 1.</param>
/// <param name="Burning">Dopalanie w tlenie z powietrza, 0 do 1.</param>
readonly record struct Plume(
    float Exit,
    float Radius,
    float Cell,
    float Core,
    float Spread,
    float Shock,
    float Burning)
{
    // shortcut: wspólny silnik na naftę i tlen; przenieść do danych rakiety,
    // gdy dojdą części.
    const double Gamma = 1.22;                  // wykładnik adiabaty spalin
    const double ChamberPressure = 10e6;        // Pa
    const double ExitPressure = 60e3;           // Pa
    const double SeaLevel = 101_325;            // Pa

    // Rzadszego powietrza strumień już nie zauważa.
    const double Vacuum = 60;                   // Pa

    const double ExitRadius = 0.75;     // w promieniach kadłuba, rocket.glsl

    static readonly double ExitMach = MachAt(ExitPressure);

    /// <summary>Liczy strumień rakiety na danej wysokości.</summary>
    /// <param name="rocket">Rakieta.</param>
    /// <param name="body">Ciało, przy którym leci.</param>
    /// <param name="altitude">Wysokość, m.</param>
    public static Plume From(Rocket rocket, Body body, double altitude)
    {
        double outside = Pressure(body, altitude);
        double mach = MachAt(Math.Max(outside, Vacuum));
        double exit = rocket.Look.Radius * ExitRadius;
        double radius = exit
            * Math.Sqrt(AreaRatio(mach) / AreaRatio(ExitMach));
        double cell = 1.2 * radius * Math.Sqrt(mach * mach - 1);

        // Gaz za krawędzią dyszy skręca o różnicę kątów Prandtla-Meyera.
        double turn = Math.Max(TurnAngle(mach) - TurnAngle(ExitMach), 0);
        double thin = 1 - Math.Min(outside / (0.1 * SeaLevel), 1);
        double mismatch = Math.Abs(Math.Log(
            ExitPressure / Math.Max(outside, Vacuum)));
        return new(
            (float)exit,
            (float)radius,
            (float)cell,
            (float)Math.Max(18 * radius, 14 * exit),
            (float)(0.075 + thin * Math.Tan(Math.Min(turn, 0.8))),
            (float)(Math.Clamp(mismatch / 0.5, 0, 1) * (1 - thin)),
            (float)Math.Clamp(outside / SeaLevel * 2, 0, 1));
    }

    /// <summary>
    /// Ciśnienie powietrza, Pa: ciężar słupa o wykładniczej gęstości.
    /// </summary>
    static double Pressure(Body body, double altitude) =>
        body.AirDensity(altitude)
        * (body.Atmosphere?.ScaleHeight ?? 0)
        * body.SurfaceGravity;

    // Liczba Macha gazu rozprężonego z komory do podanego ciśnienia.
    static double MachAt(double pressure)
    {
        double ratio = Math.Pow(
            ChamberPressure / pressure, (Gamma - 1) / Gamma);
        return Math.Sqrt(2 / (Gamma - 1) * (ratio - 1));
    }

    // Przekrój strumienia w stosunku do gardzieli.
    static double AreaRatio(double mach)
    {
        double inner =
            2 / (Gamma + 1) * (1 + (Gamma - 1) / 2 * mach * mach);
        return Math.Pow(inner, (Gamma + 1) / (2 * (Gamma - 1))) / mach;
    }

    // Kąt Prandtla-Meyera, rad.
    static double TurnAngle(double mach)
    {
        double k = Math.Sqrt((Gamma + 1) / (Gamma - 1));
        double m = Math.Sqrt(mach * mach - 1);
        return k * Math.Atan(m / k) - Math.Atan(m);
    }
}
