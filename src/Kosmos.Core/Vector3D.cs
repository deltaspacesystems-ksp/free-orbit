using System.Numerics;

namespace Kosmos;

/// <summary>
/// Wektor podwójnej precyzji. Zwykły <see cref="Vector3"/> gubi metry już
/// przy odległościach rzędu promienia planety.
/// </summary>
public readonly record struct Vector3D(double X, double Y, double Z)
{
    public static Vector3D operator +(Vector3D a, Vector3D b) =>
        new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static Vector3D operator -(Vector3D a, Vector3D b) =>
        new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static Vector3D operator -(Vector3D a) => new(-a.X, -a.Y, -a.Z);

    public static Vector3D operator *(Vector3D a, double scale) =>
        new(a.X * scale, a.Y * scale, a.Z * scale);

    public static Vector3D operator /(Vector3D a, double divisor) =>
        a * (1 / divisor);

    /// <summary>Iloczyn skalarny.</summary>
    public static double Dot(Vector3D a, Vector3D b) =>
        a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    /// <summary>Iloczyn wektorowy, układ prawoskrętny.</summary>
    public static Vector3D Cross(Vector3D a, Vector3D b) => new(
        a.Y * b.Z - a.Z * b.Y,
        a.Z * b.X - a.X * b.Z,
        a.X * b.Y - a.Y * b.X);

    /// <summary>Zamiana z pojedynczej precyzji.</summary>
    public static Vector3D From(Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>Zamiana na pojedynczą precyzję, dla karty graficznej.</summary>
    public Vector3 ToSingle() => new((float)X, (float)Y, (float)Z);

    /// <summary>Długość wektora.</summary>
    public double Length => Math.Sqrt(Dot(this, this));

    /// <summary>
    /// Ten sam kierunek o długości 1. Zero zostaje zerem zamiast NaN.
    /// </summary>
    public Vector3D Unit =>
        Length is > 0 and var length ? this / length : default;

    /// <summary>Same liczby; domyślny opis wołałby w kółko
    /// <see cref="Unit"/>.</summary>
    public override string ToString() => $"({X:G4}, {Y:G4}, {Z:G4})";
}
