namespace Kosmos.Sound;

/// <summary>Jak brzmią silniki w tej chwili, z miejsca kamery.</summary>
/// <param name="Level">Głośność, 0 do 1.</param>
/// <param name="Pitch">Najgłośniejsza częstotliwość huku, Hz.</param>
/// <param name="Bright">Wyższych dźwięków już nie słychać, Hz.</param>
/// <param name="Crackle">Ile trzasków fal uderzeniowych, 0 do 1.</param>
sealed record EngineTone(
    float Level, float Pitch, float Bright, float Crackle)
{
    /// <summary>Cisza.</summary>
    public static readonly EngineTone Silent = new(0, 200, 1000, 0);

    // Trzaski robi gęsty, gorący strumień; kolejność jak FlameKind.
    static readonly float[] Crackles = [0.55f, 0.30f, 1, 0.12f, 0];

    const double Loudest = 30e6;        // N, tyle miał Saturn V przy starcie
    const double SeaLevel = 101_325;    // Pa
    const double GasSpeed = 3000;       // m/s

    /// <summary>Liczy brzmienie silników rakiety.</summary>
    /// <param name="craft">Rakieta.</param>
    /// <param name="distance">Odległość słuchacza, m.</param>
    public static EngineTone Of(Craft craft, double distance)
    {
        double thrust = craft.ThrustNow;
        if (!craft.Burning || thrust <= 0) return Silent;
        PartType? main =
            craft.Rocket.Engines.Select(engine => engine.Type)
                .Where(craft.IsFiring).MaxBy(type => type.Thrust);
        FlameKind kind = main?.Flame ?? FlameKind.Kerosene;

        // W próżni nie słychać nic poza cichym pomrukiem przez kadłub.
        double air = Math.Min(Math.Sqrt(
            craft.Body.AirAt(craft.Altitude).Pressure / SeaLevel), 1);
        // Prawdziwa rozpiętość głośności jest za duża dla głośnika.
        double strong = Math.Pow(Math.Min(thrust / Loudest, 1), 0.22);
        double near = 1 / (1 + distance / 400);
        // Wir odrywa się od strumienia co około pięć jego średnic.
        double wide = 2 * Flames.Sum(craft).Exit;
        return new(
            (float)(strong * near * double.Lerp(0.22, 1, air)),
            (float)Math.Clamp(0.2 * GasSpeed / wide, 55, 900),
            (float)double.Lerp(170, 700 + 6500 * near, air),
            (float)(Crackles[(int)kind] * air));
    }
}
