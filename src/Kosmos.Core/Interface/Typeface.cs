using System.Numerics;
using System.Runtime.InteropServices;

namespace Kosmos.Interface;

/// <summary>
/// Pismo interfejsu: kontury liter fontu JetBrains Mono i kilka własnych
/// znaków. Jednostką jest wysokość wielkiej litery; y rośnie w dół,
/// linia pisma to 1.
/// </summary>
/// <remarks>
/// Karta wypełnia kontury sama, więc litery są ostre w każdym rozmiarze
/// i nie trzeba żadnej tekstury. Plik robi <c>narzedzia/pismo.py</c>.
/// </remarks>
static class Typeface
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

    const string File = "jetbrains-mono.glyphs";
    const float SpaceWidth = 0.387f;

    // Własne znaki mają siatkę 8 x 8, linię tej grubości i są kwadratowe.
    const float Grid = 8, IconStroke = 0.115f;

    readonly record struct Glyph(
        int First, int Count, float Width, float Stroke);

    // Nagłówek znaku w pliku.
    readonly record struct Entry(int Code, float Width, int Count);

    static readonly List<Vector4> lines = [];
    static readonly Dictionary<char, Glyph> glyphs = Load();

    /// <summary>Odcinki wszystkich konturów, dla karty.</summary>
    public static ReadOnlySpan<Vector4> Lines =>
        CollectionsMarshal.AsSpan(lines);

    static Dictionary<char, Glyph> Load()
    {
        using Stream stream = typeof(Typeface).Assembly
            .GetManifestResourceStream(File)
            ?? throw new FileNotFoundException($"Brak pisma {File}.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        int count = MemoryMarshal.Read<int>(bytes);
        var rest = bytes.AsSpan(sizeof(int));
        int table = count * Marshal.SizeOf<Entry>();

        var found = new Dictionary<char, Glyph>();
        int first = 0;
        foreach (Entry entry in MemoryMarshal.Cast<byte, Entry>(rest[..table]))
        {
            found[(char)entry.Code] = new(first, entry.Count, entry.Width, 0);
            first += entry.Count;
        }
        lines.AddRange(MemoryMarshal.Cast<byte, Vector4>(rest[table..]));
        AddIcons(found);
        return found;
    }

    static void AddIcons(Dictionary<char, Glyph> found)
    {
        void Icon(char name, params Vector4[] strokes)
        {
            found[name] = new(lines.Count, strokes.Length, 1, IconStroke / 2);
            lines.AddRange(strokes.Select(stroke => stroke / Grid));
        }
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
        Icon(Ship,
            new(1.2f, 7.4f, 4, 0.4f), new(4, 0.4f, 6.8f, 7.4f),
            new(6.8f, 7.4f, 4, 5.8f), new(4, 5.8f, 1.2f, 7.4f));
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

    // Nieznany znak wygląda jak "?", bo nazwy z modów mogą zawierać
    // cokolwiek.
    static Glyph Find(char character) =>
        glyphs.TryGetValue(character, out Glyph found) ? found : glyphs['?'];

    /// <summary>Czy znak ma swój kształt.</summary>
    public static bool Knows(char character) =>
        character == ' ' || glyphs.ContainsKey(character);

    /// <summary>Szerokość napisu w jednostkach.</summary>
    public static float Measure(string text)
    {
        float width = 0;
        foreach (char character in text) width += Advance(character);
        return width;
    }

    static float Advance(char character) =>
        character == ' ' ? SpaceWidth : Find(character).Width;

    /// <summary>Dopisuje kształty kolejnych znaków do listy.</summary>
    /// <param name="shapes">Lista kształtów.</param>
    /// <param name="text">Napis.</param>
    /// <param name="corner">Lewy górny róg, piksele.</param>
    /// <param name="size">Wysokość wielkiej litery, piksele.</param>
    /// <param name="shadow">Siła cienia, 0 do 1.</param>
    /// <param name="color">Kolor liniowy.</param>
    public static void Write(
        List<Shape> shapes,
        string text,
        Vector2 corner,
        float size,
        float shadow,
        Vector4 color)
    {
        // Linia pisma na granicy pikseli, bo inaczej poziome kreski szarzeją.
        corner.Y = MathF.Round(corner.Y + size) - size;
        foreach (char character in text)
        {
            if (character != ' ')
            {
                Glyph glyph = Find(character);
                float stroke = glyph.Stroke == 0
                    ? 0
                    : Math.Max(glyph.Stroke * size, 0.6f);
                shapes.Add(new()
                {
                    Kind  = ShapeKind.Glyph,
                    Place = new(corner, glyph.Width * size, size),
                    Color = color,
                    Edge  = new(stroke, shadow, 0, 0),
                    A     = glyph.First,
                    B     = glyph.Count,
                    C     = size,
                });
            }
            corner.X += Advance(character) * size;
        }
    }
}
