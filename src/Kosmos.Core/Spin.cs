using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Obrót ciała wokół osi i jej nachylenie.</summary>
public sealed record Spin
{
    /// <summary>
    /// Czas pełnego obrotu względem gwiazd, s; ujemny = obrót na zachód.
    /// </summary>
    public required double Day { get; init; }

    /// <summary>
    /// W którą stronę patrzy południk 0 na starcie, stopnie; 0 to kierunek
    /// od gwiazdy do perycentrum, dalej w stronę obiegu.
    /// </summary>
    public double Phase { get; init; }

    /// <summary>Nachylenie osi do osi orbity, stopnie.</summary>
    public double Tilt { get; init; }

    /// <summary>
    /// Miejsce na orbicie, gdzie na północy zaczyna się zima, bo biegun jest
    /// tam odchylony od gwiazdy; kąt od perycentrum, stopnie.
    /// </summary>
    public double WinterAt { get; init; }

    /// <summary>Kierunek od środka ciała do bieguna północnego.</summary>
    internal Vector3D Pole
    {
        get
        {
            double tilt = double.DegreesToRadians(Tilt);
            double winter = double.DegreesToRadians(WinterAt);
            Vector3D outward =
                new(Portable.Sin(winter), Portable.Cos(winter), 0);
            return outward * Portable.Sin(tilt)
                - BodyAxes.Fixed.South * Portable.Cos(tilt);
        }
    }

    /// <summary>Kierunki osi ciała w podanym czasie świata.</summary>
    internal BodyAxes AxesAt(double time)
    {
        Vector3D pole = Pole, forward = BodyAxes.Fixed.Meridian;
        Vector3D start = (forward - pole * Dot(forward, pole)).Unit;
        double days = time / Day;
        double angle = double.DegreesToRadians(Phase)
            + Math.Tau * (days - Math.Floor(days));
        Vector3D meridian = start * Portable.Cos(angle)
            + Cross(pole, start) * Portable.Sin(angle);
        return new(Cross(pole, meridian), meridian, -pole);
    }
}

/// <summary>
/// Osie ciała w świecie. W jego własnym układzie +Y to południk 0 na równiku,
/// +X to 90 stopni na wschód, a -Z to biegun północny.
/// </summary>
/// <param name="East">Lokalne +X.</param>
/// <param name="Meridian">Lokalne +Y.</param>
/// <param name="South">Lokalne +Z.</param>
public readonly record struct BodyAxes(
    Vector3D East, Vector3D Meridian, Vector3D South)
{
    /// <summary>Osie ciała, które się nie obraca.</summary>
    public static BodyAxes Fixed { get; } =
        new(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

    /// <summary>Wektor ze świata w układzie ciała.</summary>
    public Vector3D ToLocal(Vector3D v) =>
        new(Dot(v, East), Dot(v, Meridian), Dot(v, South));

    /// <summary>Wektor z układu ciała w świecie.</summary>
    public Vector3D ToWorld(Vector3D v) =>
        East * v.X + Meridian * v.Y + South * v.Z;
}
