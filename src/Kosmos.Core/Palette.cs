using System.Numerics;

namespace Kosmos;

/// <summary>
/// Kolory interfejsu i linii: liniowy RGB i krycie. Biel i szarości na
/// czerni; kolor ma tylko to, co wymaga uwagi.
/// </summary>
static class Palette
{
    /// <summary>Wartości i nazwy.</summary>
    public static readonly Vector4 Light = new(0.90f, 0.90f, 0.90f, 1);

    /// <summary>Podpisy i cudze orbity.</summary>
    public static readonly Vector4 Muted = new(0.90f, 0.90f, 0.92f, 0.34f);

    /// <summary>Ostrzeżenia, nos na kuli i tor statku.</summary>
    public static readonly Vector4 Signal = new(1, 0.21f, 0.03f, 1);

    /// <summary>Napis na jasnym tle.</summary>
    public static readonly Vector4 Dark = new(0.006f, 0.006f, 0.007f, 1);

    /// <summary>Cień pod przyrządami, przyciemnia widok.</summary>
    public static readonly Vector4 Shade = new(0.002f, 0.002f, 0.003f, 0.88f);

    /// <summary>Wybrana pozycja, pusty łuk.</summary>
    public static readonly Vector4 Fill = new(1, 1, 1, 0.085f);
}
