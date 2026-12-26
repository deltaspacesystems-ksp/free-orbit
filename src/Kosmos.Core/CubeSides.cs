namespace Kosmos;

/// <summary>
/// Kula rozłożona na sześć ścian sześcianu w kolejności Vulkana. Dzięki temu
/// mapa nie ściska się przy biegunach, a karta czyta ją samym kierunkiem.
/// </summary>
static class CubeSides
{
    /// <summary>Liczba ścian.</summary>
    public const int Count = 6;

    /// <summary>
    /// Ściana i miejsce na niej w skali -1..1, według specyfikacji Vulkana.
    /// </summary>
    public static (int Face, double S, double T) OnCube(Vector3D v)
    {
        double x = Math.Abs(v.X), y = Math.Abs(v.Y), z = Math.Abs(v.Z);
        if (x >= y && x >= z)
            return v.X > 0
                ? (0, -v.Z / x, -v.Y / x)
                : (1, v.Z / x, -v.Y / x);
        if (y >= z)
            return v.Y > 0
                ? (2, v.X / y, v.Z / y)
                : (3, v.X / y, -v.Z / y);
        return v.Z > 0
            ? (4, v.X / z, -v.Y / z)
            : (5, -v.X / z, -v.Y / z);
    }

    /// <summary>Kierunek od środka dla miejsca na ścianie.</summary>
    public static Vector3D FromCube(
        int face, double s, double t) => face switch
    {
        0 => new(1, -t, -s),
        1 => new(-1, -t, s),
        2 => new(s, 1, t),
        3 => new(s, -1, -t),
        4 => new(s, -t, 1),
        _ => new(-s, -t, -1),
    };
}
