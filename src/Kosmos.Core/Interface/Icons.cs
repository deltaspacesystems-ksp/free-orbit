using System.Numerics;

namespace Kosmos.Interface;

/// <summary>
/// Własne znaki interfejsu, rysowane kreskami. W napisach to pojedyncze
/// litery z prywatnej części Unicode.
/// </summary>
static class Icons
{
    /// <summary>Znak kierunku lotu, do użycia w napisach.</summary>
    public const char Prograde = '\uE001';

    /// <summary>Znak kierunku przeciwnego do lotu.</summary>
    public const char Retrograde = '\uE002';

    /// <summary>Znak pionu.</summary>
    public const char Vertical = '\uE003';

    /// <summary>Znak nosa rakiety na środku sztucznego horyzontu.</summary>
    public const char Nose = '\uE004';

    /// <summary>Znak statku na mapie.</summary>
    public const char Ship = '\uE005';

    /// <summary>Prostopadle do orbity, na jej północ.</summary>
    public const char Normal = '\uE006';

    /// <summary>Prostopadle do orbity, na jej południe.</summary>
    public const char Antinormal = '\uE007';

    /// <summary>W płaszczyźnie orbity, od planety.</summary>
    public const char RadialOut = '\uE008';

    /// <summary>W płaszczyźnie orbity, do planety.</summary>
    public const char RadialIn = '\uE009';

    // Znaki mają siatkę 8 x 8 i linię tej grubości, w wysokościach znaku.
    const float Grid = 8, Stroke = 0.115f;

    static readonly Dictionary<char, Vector4[]> icons = Load();

    /// <summary>Czy napis to jeden ze znaków.</summary>
    public static bool Has(string text) =>
        text.Length == 1 && icons.ContainsKey(text[0]);

    /// <summary>Rysuje znak.</summary>
    /// <param name="icon">Napis z jednym znakiem.</param>
    /// <param name="corner">Lewy górny róg, piksele.</param>
    /// <param name="size">Bok, piksele.</param>
    /// <param name="thicker">O ile piksele pogrubić linie.</param>
    /// <param name="color">Kolor liniowy.</param>
    public static void Draw(
        string icon, Vector2 corner, float size, float thicker,
        Vector4 color)
    {
        float width = Math.Max(Stroke * size, 1.2f) + thicker;
        foreach (Vector4 stroke in icons[icon[0]])
        {
            Vector4 line = stroke * size;
            var from = corner + new Vector2(line.X, line.Y);
            var to = corner + new Vector2(line.Z, line.W);
            // Kropka to kreska bez długości.
            if (from == to) Gui.Dot(from, 0.75f * width, color);
            else Gui.Line(from, to, width, color);
        }
    }

    static Dictionary<char, Vector4[]> Load()
    {
        var found = new Dictionary<char, Vector4[]>();
        void Icon(char name, params Vector4[] strokes) => found[name] =
            [.. strokes.Select(stroke => stroke / Grid)];
        Vector4[] ring = [.. Ring(new(4, 4), 2.3f)];
        Vector4 dot = new(4, 4, 4, 4);
        Icon(Prograde,
            [.. ring, dot, new(4, 1.7f, 4, -0.4f), new(1.7f, 4, -0.4f, 4),
                new(6.3f, 4, 8.4f, 4)]);
        Icon(Retrograde,
            [.. ring, new(2.4f, 2.4f, 5.6f, 5.6f),
                new(5.6f, 2.4f, 2.4f, 5.6f), new(4, 6.3f, 4, 8.4f),
                new(2, 2.8f, 0.2f, 1.8f), new(6, 2.8f, 7.8f, 1.8f)]);
        Icon(Vertical,
            new(4, 0.6f, 4, 7.4f), new(1.4f, 3.2f, 4, 0.6f),
            new(4, 0.6f, 6.6f, 3.2f));
        Icon(Nose,
            new(-2.5f, 4, 1.8f, 4), new(1.8f, 4, 4, 6), new(4, 6, 6.2f, 4),
            new(6.2f, 4, 10.5f, 4), dot);
        Vector4[] peak =
        [
            new(4, 0.8f, 7.6f, 6.6f), new(7.6f, 6.6f, 0.4f, 6.6f),
            new(0.4f, 6.6f, 4, 0.8f),
        ];
        // Ten sam trójkąt do góry nogami.
        Vector4 flip = new(0, Grid, 0, Grid), upsideDown = new(1, -1, 1, -1);
        Icon(Normal, [.. peak, dot]);
        Icon(Antinormal,
            [.. peak.Select(side => flip + side * upsideDown), dot]);
        // Kreski na skos: na zewnątrz okręgu albo do środka.
        Icon(RadialOut,
            [.. ring, dot, .. Diagonals(2.3f, 4.2f)]);
        Icon(RadialIn,
            [.. ring, .. Diagonals(0.9f, 2.3f)]);
        Icon(Ship,
            new(1.2f, 7.4f, 4, 0.4f), new(4, 0.4f, 6.8f, 7.4f),
            new(6.8f, 7.4f, 4, 5.8f), new(4, 5.8f, 1.2f, 7.4f));
        return found;
    }

    // Cztery kreski na skos, od i do podanej odległości od środka znaku.
    static IEnumerable<Vector4> Diagonals(float from, float to)
    {
        var center = new Vector2(Grid / 2);
        Vector2[] directions = [new(1, 1), new(1, -1), new(-1, 1), new(-1)];
        return directions.Select(Vector2.Normalize).Select(
            direction => new Vector4(
                center + from * direction,
                (center + to * direction).X, (center + to * direction).Y));
    }

    static IEnumerable<Vector4> Ring(Vector2 center, float radius)
    {
        const int sides = 28;
        Vector2 At(int side)
        {
            (float sin, float cos) = MathF.SinCos(MathF.Tau * side / sides);
            return center + radius * new Vector2(cos, sin);
        }
        return Enumerable.Range(0, sides).Select(
            side => new Vector4(At(side), At(side + 1).X, At(side + 1).Y));
    }
}
