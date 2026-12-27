using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Co powietrze robi ze statkiem, w jego własnym układzie.</summary>
/// <param name="Force">Siła, N.</param>
/// <param name="Torque">Moment siły wokół środka masy, N·m.</param>
/// <param name="Bending">Siła, która gnie kadłub w poprzek, N.</param>
readonly record struct AirPush(
    Vector3D Force, Vector3D Torque, double Bending)
{
    /// <summary>Dokłada siłę przyłożoną w osi kadłuba.</summary>
    /// <param name="force">Siła, N.</param>
    /// <param name="arm">O ile metrów przed środkiem masy działa.</param>
    public AirPush With(Vector3D force, double arm) =>
        With(force, new Vector3D(0, arm, 0));

    /// <summary>Dokłada siłę.</summary>
    /// <param name="force">Siła, N.</param>
    /// <param name="arm">Gdzie działa względem środka masy, m.</param>
    public AirPush With(Vector3D force, Vector3D arm) => this with
    {
        Force  = Force + force,
        Torque = Torque + Cross(arm, force),
    };
}

/// <summary>
/// Siły powietrza. Każda część rakiety czuje własny opływ i ciągnie w swoim
/// miejscu, więc z samych sił wychodzi też to, czy rakieta sama ustawia się
/// nosem do przodu, czy się przewraca, i jak szybko gaśnie jej kołysanie.
/// </summary>
static class Aerodynamics
{
    // Siła nośna rośnie z kątem natarcia, 1/rad, aż do przeciągnięcia.
    const double LiftSlope = 4.5, StallStarts = 0.26, StallEnds = 0.40;

    // Po przeciągnięciu skrzydło działa jak zwykła płaska płyta.
    const double PlateLift = 1.8;

    const double WingDrag = 0.01;

    // Kadłub ustawiony bokiem stawia opór jak walec, a dyszą do przodu jak
    // płaska tarcza.
    const double SidewaysDrag = 1.1, BaseDrag = 1;

    // Tyle odcinków kadłuba liczymy osobno: przy obrocie jego końce mają
    // inny opływ niż środek i to hamuje obrót.
    const int HullParts = 4;

    // Smukły koniec, który idzie przodem, odchyla powietrze jak skrzydło:
    // 2 na radian na polu przekroju (teoria smukłych ciał).
    const double TipSlope = 2;

    // Tuż powyżej prędkości dźwięku opór skacze, bo rakieta pcha przed sobą
    // falę uderzeniową. Mnożniki oporu przy małej prędkości.
    const double WaveStarts = 0.8, WavePeak = 1.1;
    const double PeakDrag = 2, HypersonicDrag = 1.2;

    // Kształt stateczników i skrzydeł w promieniach kadłuba i cięciwach, jak
    // w rocket.glsl.
    const double FinRoot = 3.5, FinTaper = 0.9, FinPlace = 2.2;
    const double WingBack = 1.7, SlowWing = 0.54, FastWing = 0.36;

    static readonly Vector3D Ahead = new(0, 1, 0);
    static readonly Vector3D Sideways = new(1, 0, 0);
    static readonly Vector3D Belly = new(0, 0, 1);

    /// <summary>Siła i moment powietrza.</summary>
    /// <param name="rocket">Rakieta, na którą działa powietrze.</param>
    /// <param name="flow">
    /// Prędkość względem powietrza w układzie statku, m/s.
    /// </param>
    /// <param name="spin">Obrót w układzie statku, rad/s.</param>
    /// <param name="air">Powietrze wokół statku.</param>
    /// <param name="center">Środek masy, m od podstawy.</param>
    /// <param name="bent">
    /// Wychylenia płatów z <see cref="Rocket.Surfaces"/>, -1 do 1, a NaN
    /// znaczy złożony; puste = wszystkie prosto.
    /// </param>
    public static AirPush On(
        Rocket rocket, Vector3D flow, Vector3D spin, in Air air,
        double center, ReadOnlySpan<double> bent = default)
    {
        double speed = flow.Length;
        if (speed < 1e-6 || air.Density == 0) return default;

        double half = 0.5 * air.Density, mach = speed / air.SoundSpeed;
        // Prędkość miejsca na osi kadłuba względem powietrza.
        Vector3D FlowAt(double place) =>
            flow + Cross(spin, Ahead * (place - center));

        RocketLook look = rocket.Look;
        double radius = look.Radius, section = Math.PI * radius * radius;
        var push = new AirPush().With(
            Ahead * (-half * flow.Y * Math.Abs(flow.Y) * WaveDrag(mach)
                * (flow.Y > 0
                    ? rocket.DragArea
                    : Math.Max(BaseDrag * section, rocket.DragArea))),
            0);

        double part = look.Length / HullParts;
        for (int i = 0; i < HullParts; i++)
        {
            double place = (i + 0.5) * part;
            Vector3D across = Across(FlowAt(place));
            double fast = across.Length;
            push = push.With(
                across * (-half * fast * SidewaysDrag * 2 * radius * part
                    * WaveDrag(fast / air.SoundSpeed)),
                place - center);
        }
        double tip = flow.Y > 0 ? look.Length - look.NoseLength / 2 : 0;
        Vector3D atTip = FlowAt(tip);
        push = push.With(
            Across(atTip)
                * (-half * Math.Abs(atTip.Y) * TipSlope * section),
            tip - center);
        push = push with { Bending = Across(push.Force).Length };

        if (rocket.Surfaces.Length > 0)
        {
            for (int i = 0; i < rocket.Surfaces.Length; i++)
                if (bent.Length == 0 || !double.IsNaN(bent[i]))
                    push = With(
                        push, rocket.Surfaces[i], flow, spin, air, center,
                        bent.Length == 0 ? 0 : bent[i]);
            return push;
        }
        double fins = FinArea(look), finPlace = FinPlace * radius;
        if (fins > 0)
        {
            Vector3D atFins = FlowAt(finPlace);
            push = push
                .With(Plate(atFins, Belly, fins, half, mach),
                    finPlace - center)
                .With(Plate(atFins, Sideways, fins, half, mach),
                    finPlace - center);
            // Obrót wokół osi kadłuba hamują wszystkie cztery.
            double reach = radius + look.FinSpan / 2;
            push = push with
            {
                Torque = push.Torque - Ahead * (spin.Y * half * speed
                    * 2 * fins * LiftSlope * reach * reach),
            };
        }
        if (rocket.WingArea > 0)
        {
            double wings = WingPlace(look, mach);
            push = push.With(
                Plate(FlowAt(wings), Belly, rocket.WingArea, half, mach),
                wings - center);
        }
        return push;
    }

    static AirPush With(
        AirPush push, in AirSurface surface, Vector3D flow, Vector3D spin,
        in Air air, double center, double bent)
    {
        Vector3D arm = surface.PlaceAt(flow.Length / air.SoundSpeed)
            - Ahead * center;
        return push.With(
            surface.Force(flow + Cross(spin, arm), bent, air), arm);
    }

    /// <summary>
    /// O ile zmieni moment w N·m pełne wychylenie płata; po to, żeby każdy
    /// skręcił we właściwą stronę, także gdy statek leci tyłem.
    /// </summary>
    public static Vector3D Turned(
        in AirSurface surface, Vector3D flow, Vector3D spin, in Air air,
        double center)
    {
        // Mały kąt, bo przy dużym płat może się już przeciągnąć.
        const double probe = 0.25;
        return (With(default, surface, flow, spin, air, center, probe).Torque
            - With(default, surface, flow, spin, air, center, -probe).Torque)
            / (2 * probe);
    }

    static Vector3D Across(Vector3D flow) => new(flow.X, 0, flow.Z);

    // Skuteczne pole dwóch przeciwległych stateczników, m². Przy kadłubie
    // opływ przyspiesza, więc ciągną mocniej, niż wynika z ich pola (wzór
    // Barrowmana).
    static double FinArea(RocketLook look) => 2 * look.FinSpan
        * Math.Max(FinRoot * look.Radius - FinTaper * look.FinSpan, 0)
        * (1 + look.Radius / (look.Radius + look.FinSpan));

    // Gdzie ciągną skrzydła, m od podstawy. Powyżej prędkości dźwięku to
    // miejsce ucieka do tyłu i nos opada.
    static double WingPlace(RocketLook look, double mach) =>
        WingBack * look.Radius + look.WingChord * Portable.Lerp(
            SlowWing, FastWing,
            Math.Clamp((mach - WaveStarts) / 0.4, 0, 1));

    // Siła na płaszczyźnie o danym polu, zwróconej w stronę normal.
    static Vector3D Plate(
        Vector3D flow, Vector3D normal, double area, double half, double mach)
    {
        double speed = flow.Length;
        if (speed < 1e-6) return default;
        double sine = Math.Clamp(Dot(flow, normal) / speed, -1, 1);
        return normal * (-half * speed * speed * area
                * LiftCoefficient(sine, mach))
            - flow * (half * speed * area * WingDrag);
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
        double attack = Portable.Asin(sine);
        double stall = Math.Clamp(
            (Math.Abs(attack) - StallStarts) / (StallEnds - StallStarts),
            0,
            1);
        return Portable.Lerp(slope * attack, PlateLift * sine, stall);
    }
}
