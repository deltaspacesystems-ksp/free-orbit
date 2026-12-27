using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Miejsce, w którym statek czegoś dotyka.</summary>
/// <param name="Spot">Miejsce względem środka masy, m.</param>
/// <param name="Normal">Kierunek, w którym odpycha, długości 1.</param>
/// <param name="Depth">Jak głęboko już wszedł, m.</param>
/// <param name="Roll">
/// Dokąd toczy się koło, długości 1; zero = to nie koło.
/// </param>
/// <param name="Brake">Jak mocno hamuje to koło, część nacisku.</param>
readonly record struct Contact(
    Vector3D Spot, Vector3D Normal, double Depth, Vector3D Roll = default,
    double Brake = 0);

/// <summary>
/// Bryła w czasie zderzenia. Wszystkie wektory są w jednym układzie, na
/// przykład ciała, po którym statek jeździ.
/// </summary>
struct Mover
{
    /// <summary>Prędkość środka masy, m/s.</summary>
    public Vector3D Velocity;

    /// <summary>Obrót, rad/s.</summary>
    public Vector3D Spin;

    /// <summary>Oś kadłuba.</summary>
    public Vector3D Nose;

    /// <summary>1 / masa; 0 = nie do ruszenia.</summary>
    public double Lightness;

    /// <summary>1 / moment bezwładności w poprzek i wokół osi.</summary>
    public double EasyPitch, EasyRoll;

    /// <summary>Prędkość punktu bryły, m/s.</summary>
    public readonly Vector3D At(Vector3D spot) =>
        Velocity + Cross(Spin, spot);

    readonly Vector3D Turned(Vector3D torque) => torque * EasyPitch
        + Nose * (Dot(torque, Nose) * (EasyRoll - EasyPitch));

    /// <summary>O ile m/s ruszy punkt popchnięty o 1 N·s.</summary>
    public readonly double Yields(Vector3D spot, Vector3D way) => Lightness
        + Dot(way, Cross(Turned(Cross(spot, way)), spot));

    /// <summary>Popycha bryłę w punkcie, N·s.</summary>
    public void Push(Vector3D spot, Vector3D impulse)
    {
        Velocity += impulse * Lightness;
        Spin += Turned(Cross(spot, impulse));
    }
}

/// <summary>
/// Odpycha bryły, które się dotykają: kolejne popchnięcia w każdym miejscu,
/// aż żadne nie wchodzi głębiej, a tarcie hamuje ślizganie.
/// </summary>
static class Contacts
{
    // Metal na betonie i skale.
    const double Friction = 0.6;

    // Opona trzyma na boki mocniej, niż metal szoruje.
    const double Grip = 0.8;

    const int Rounds = 24;

    // Tyle zostaje zagłębione, żeby dotyk nie znikał co drugi takt, m.
    const double Slop = 0.01;

    // Najdalsze wypchnięcie w jednym takcie, m.
    const double FarthestShift = 0.3;

    /// <summary>Najszybsze zbliżanie się w tych miejscach, m/s.</summary>
    /// <param name="touches">Miejsca; Spot liczy się dla pierwszej.</param>
    /// <param name="first">Bryła odpychana wzdłuż Normal.</param>
    /// <param name="second">Druga bryła.</param>
    /// <param name="between">Od środka masy pierwszej do drugiej, m.</param>
    public static (double Into, double Along) Speed(
        List<Contact> touches, in Mover first, in Mover second,
        Vector3D between)
    {
        double into = 0, along = 0;
        foreach (Contact touch in touches)
        {
            Vector3D speed = first.At(touch.Spot)
                - second.At(touch.Spot - between);
            double closing = -Dot(speed, touch.Normal);
            into = Math.Max(into, closing);
            if (touch.Roll != default) continue;
            along = Math.Max(along, (speed + touch.Normal * closing).Length);
        }
        return (into, along);
    }

    /// <summary>Zmienia prędkości tak, żeby bryły się nie przenikały.
    /// </summary>
    /// <inheritdoc cref="Speed"/>
    public static void Solve(
        List<Contact> touches, ref Mover first, ref Mover second,
        Vector3D between)
    {
        Span<double> pressed = stackalloc double[touches.Count];
        Span<Vector3D> rubbed = stackalloc Vector3D[touches.Count];
        for (int round = 0; round < Rounds; round++)
            for (int i = 0; i < touches.Count; i++)
            {
                Contact touch = touches[i];
                (Vector3D spot, Vector3D normal) =
                    (touch.Spot, touch.Normal);
                Vector3D other = spot - between;
                Vector3D speed = first.At(spot) - second.At(other);
                double press = Math.Max(
                    pressed[i] - Dot(speed, normal)
                        / (first.Yields(spot, normal)
                            + second.Yields(other, normal)),
                    0);
                Vector3D impulse = normal * (press - pressed[i]);
                pressed[i] = press;
                if (touch.Roll != default)
                {
                    first.Push(spot, impulse);
                    second.Push(other, -impulse);
                    Hold(touch, press, ref rubbed[i], ref first, ref second,
                        between);
                    continue;
                }

                Vector3D sliding = speed - normal * Dot(speed, normal);
                double fast = sliding.Length;
                if (fast > 1e-9)
                {
                    Vector3D way = sliding / fast;
                    Vector3D rub = rubbed[i] - way * (fast
                        / (first.Yields(spot, way)
                            + second.Yields(other, way)));
                    double most = Friction * press, size = rub.Length;
                    if (size > most) rub *= most / size;
                    impulse += rub - rubbed[i];
                    rubbed[i] = rub;
                }
                first.Push(spot, impulse);
                second.Push(other, -impulse);
            }
    }

    // Koło toczy się prawie bez oporu, a na boki trzyma. Rubbed to już dane
    // popchnięcia: X wzdłuż, Y w poprzek.
    static void Hold(
        in Contact touch, double press, ref Vector3D rubbed,
        ref Mover first, ref Mover second, Vector3D between)
    {
        Vector3D spot = touch.Spot, other = spot - between;
        double Rub(
            Vector3D way, double before, double most, ref Mover one,
            ref Mover two)
        {
            double speed = Dot(one.At(spot) - two.At(other), way);
            double after = Math.Clamp(
                before - speed / (one.Yields(spot, way)
                    + two.Yields(other, way)),
                -most, most);
            Vector3D impulse = way * (after - before);
            one.Push(spot, impulse);
            two.Push(other, -impulse);
            return after;
        }
        double along = Rub(
            touch.Roll, rubbed.X, touch.Brake * press, ref first, ref second);
        double across = Rub(
            Cross(touch.Normal, touch.Roll), rubbed.Y, Grip * press,
            ref first, ref second);
        rubbed = new(along, across, 0);
    }

    /// <summary>O ile przesunąć bryłę, żeby wyszła z przeszkód, m.</summary>
    public static Vector3D Shift(List<Contact> touches)
    {
        Vector3D shift = default;
        foreach (Contact touch in touches)
        {
            double left =
                touch.Depth - Slop - Dot(shift, touch.Normal);
            if (left > 0) shift += touch.Normal * (0.4 * left);
        }
        double far = shift.Length;
        return far > FarthestShift ? shift * (FarthestShift / far) : shift;
    }
}
