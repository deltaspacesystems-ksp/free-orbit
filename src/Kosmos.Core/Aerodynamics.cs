using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Siły powietrza na rakiecie: opór i siła nośna skrzydeł.</summary>
static class Aerodynamics
{
    // Siła nośna rośnie z kątem natarcia, 1/rad, aż do przeciągnięcia.
    const double LiftSlope = 4.5, StallStarts = 0.26, StallEnds = 0.40;

    // Po przeciągnięciu skrzydło działa jak zwykła płaska płyta.
    const double PlateLift = 1.8;

    const double WingDrag = 0.01;

    // Kadłub ustawiony bokiem stawia opór jak walec, a dyszą do przodu jak
    // płaska tarcza.
    const double SidewaysDrag = 2.2, BaseDrag = 1;

    // Tuż powyżej prędkości dźwięku opór skacze, bo rakieta pcha przed sobą
    // falę uderzeniową. Mnożniki oporu przy małej prędkości.
    const double WaveStarts = 0.8, WavePeak = 1.1;
    const double PeakDrag = 2, HypersonicDrag = 1.2;

    /// <summary>Siła w niutonach.</summary>
    /// <param name="rocket">Rakieta, na którą działa powietrze.</param>
    /// <param name="flow">Prędkość względem powietrza, m/s.</param>
    /// <param name="density">Gęstość powietrza, kg/m³.</param>
    /// <param name="mach">Prędkość w stosunku do prędkości dźwięku.</param>
    /// <param name="nose">Kierunek nosa.</param>
    /// <param name="wingNormal">Kierunek prostopadły do skrzydeł.</param>
    public static Vector3D Force(
        Rocket rocket,
        Vector3D flow,
        double density,
        double mach,
        Vector3D nose,
        Vector3D wingNormal)
    {
        double speed = flow.Length;
        if (speed < 1e-6) return default;

        double half = 0.5 * density * WaveDrag(mach);
        double ahead = Dot(flow, nose);
        Vector3D across = flow - nose * ahead;
        double radius = rocket.Look.Radius;
        double sideArea = SidewaysDrag * radius * rocket.Look.Length;
        double endArea = double.Lerp(
            rocket.DragArea,
            Math.Max(BaseDrag * Math.PI * radius * radius, rocket.DragArea),
            Math.Max(-ahead / speed, 0));
        Vector3D hull = flow * (half * speed * endArea)
            + across * (half * across.Length * sideArea);

        double sine = Math.Clamp(Dot(flow, wingNormal) / speed, -1, 1);
        double lift = 0.5 * density * speed * speed
            * rocket.WingArea * LiftCoefficient(sine, mach);
        Vector3D wings = wingNormal * lift
            + flow * (half * speed * rocket.WingArea * WingDrag);
        return -hull - wings;
    }

    static double WaveDrag(double mach)
    {
        if (mach > WavePeak)
            return HypersonicDrag
                + (PeakDrag - HypersonicDrag) * WavePeak / mach;
        double rise = Math.Clamp(
            (mach - WaveStarts) / (WavePeak - WaveStarts), 0, 1);
        return 1 + (PeakDrag - 1) * rise * rise * (3 - 2 * rise);
    }

    static double LiftCoefficient(double sine, double mach)
    {
        // Powyżej dźwięku obowiązuje wzór Ackereta, 4 / √(M² - 1).
        double slope = Math.Min(
            LiftSlope, 4 / Math.Sqrt(Math.Max(mach * mach - 1, 1e-6)));
        double attack = Math.Asin(sine);
        double stall = Math.Clamp(
            (Math.Abs(attack) - StallStarts) / (StallEnds - StallStarts),
            0,
            1);
        return double.Lerp(slope * attack, PlateLift * sine, stall);
    }
}
