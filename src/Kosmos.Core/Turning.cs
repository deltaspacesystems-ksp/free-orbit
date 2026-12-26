using System.Numerics;
using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>
/// Obroty w fizyce. Metody <see cref="Quaternion"/> i <see cref="Vector3"/>
/// używają FMA tylko na procesorach, które go mają, więc ten sam lot dawałby
/// różne wyniki na różnych komputerach. Zwykłe mnożenie daje wszędzie to
/// samo.
/// </summary>
static class Turning
{
    /// <summary>Wektor obrócony o <paramref name="rotation"/>.</summary>
    public static Vector3D Rotate(Quaternion rotation, Vector3D v)
    {
        Vector3D axis = AxisOf(rotation);
        Vector3D twist = Cross(axis, v) * 2;
        return v + twist * rotation.W + Cross(axis, twist);
    }

    /// <summary>Odwrotność <see cref="Rotate"/>.</summary>
    public static Vector3D RotateBack(Quaternion rotation, Vector3D v) =>
        Rotate(
            new(-rotation.X, -rotation.Y, -rotation.Z, rotation.W), v);

    /// <summary>
    /// <paramref name="rotation"/> po dodatkowym obrocie we własnym układzie.
    /// </summary>
    /// <param name="rotation">Obrót przed zmianą.</param>
    /// <param name="axis">Oś o długości 1, w obracanym układzie.</param>
    /// <param name="angle">Kąt, rad.</param>
    public static Quaternion Turn(
        Quaternion rotation, Vector3D axis, double angle)
    {
        Vector3D added = axis * Portable.Sin(angle / 2);
        return Multiply(
            AxisOf(rotation), rotation.W, added, Portable.Cos(angle / 2));
    }

    /// <summary>
    /// Obrót, który lokalne osie X, Y i Z ustawia w podanych kierunkach,
    /// prostopadłych i o długości 1.
    /// </summary>
    public static Quaternion FromAxes(Vector3D x, Vector3D y, Vector3D z)
    {
        static double Part(double sum, double sign) =>
            Math.CopySign(Math.Sqrt(Math.Max(1 + sum, 0)) / 2, sign);

        return new(
            (float)Part(x.X - y.Y - z.Z, y.Z - z.Y),
            (float)Part(y.Y - x.X - z.Z, z.X - x.Z),
            (float)Part(z.Z - x.X - y.Y, x.Y - y.X),
            (float)Part(x.X + y.Y + z.Z, 1));
    }

    /// <summary>
    /// <paramref name="rotation"/> po najkrótszym obrocie świata, który
    /// kierunek <paramref name="from"/> przenosi na <paramref name="to"/>.
    /// </summary>
    public static Quaternion Swing(
        Quaternion rotation, Vector3D from, Vector3D to)
    {
        double real = 1 + Dot(from, to);
        // Przy zwrocie o 180 stopni oś jest dowolna; nic nie robimy.
        return real < 1e-9
            ? rotation
            : Multiply(Cross(from, to), real, AxisOf(rotation), rotation.W);
    }

    /// <summary>Najpierw obrót second, potem first.</summary>
    public static Quaternion Combine(Quaternion first, Quaternion second) =>
        Multiply(AxisOf(first), first.W, AxisOf(second), second.W);

    // Złożenie obrotów (a, aw) i (b, bw), od razu o długości 1.
    static Quaternion Multiply(
        Vector3D a, double aw, Vector3D b, double bw)
    {
        Vector3D v = a * bw + b * aw + Cross(a, b);
        double real = aw * bw - Dot(a, b);
        double length = Math.Sqrt(Dot(v, v) + real * real);
        return new((v / length).ToSingle(), (float)(real / length));
    }

    static Vector3D AxisOf(Quaternion rotation) =>
        new(rotation.X, rotation.Y, rotation.Z);
}
