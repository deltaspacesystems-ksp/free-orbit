using System.Numerics;

namespace Kosmos;

/// <summary>
/// Kolory interfejsu i linii: liniowy RGB i krycie. Biel i szarości na
/// czerni; kolor ma tylko to, co wymaga uwagi, i znaki kierunków na kuli.
/// </summary>
static class Palette
{
    /// <summary>Wartości i nazwy.</summary>
    public static readonly Vector4 Light = new(0.90f, 0.90f, 0.90f, 1);

    /// <summary>Podpisy i cudze orbity.</summary>
    public static readonly Vector4 Muted = new(0.90f, 0.90f, 0.92f, 0.34f);

    /// <summary>Ostrzeżenia, nos na kuli i tor statku.</summary>
    public static readonly Vector4 Signal = new(1, 0.21f, 0.03f, 1);

    /// <summary>Kierunek ruchu i przeciwny.</summary>
    public static readonly Vector4 Motion = new(0.55f, 0.90f, 0.08f, 1);

    /// <summary>Prostopadle do płaszczyzny orbity.</summary>
    public static readonly Vector4 Normal = new(0.62f, 0.20f, 1, 1);

    /// <summary>W płaszczyźnie orbity, od planety i do niej.</summary>
    public static readonly Vector4 Radial = new(0.06f, 0.65f, 0.95f, 1);

    /// <summary>Napis na jasnym tle.</summary>
    public static readonly Vector4 Dark = new(0.006f, 0.006f, 0.007f, 1);

    /// <summary>Cień pod przyrządami, przyciemnia widok.</summary>
    public static readonly Vector4 Shade = new(0.002f, 0.002f, 0.003f, 0.88f);

    /// <summary>Wybrana pozycja, pusty łuk.</summary>
    public static readonly Vector4 Fill = new(1, 1, 1, 0.085f);
}
