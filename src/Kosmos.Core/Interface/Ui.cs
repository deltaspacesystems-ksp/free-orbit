using System.Numerics;
using Kosmos.Rendering;

namespace Kosmos.Interface;

/// <summary>Do której strony wyrównać napis względem podanego x.</summary>
enum Align
{
    Left,
    Center,
    Right,
}

/// <summary>Kolory przycisków na jednym rodzaju tła.</summary>
/// <param name="Plain">Tło; zerowe krycie = bez tła.</param>
/// <param name="Over">Tło pod wskaźnikiem.</param>
/// <param name="Active">Tło włączonego.</param>
/// <param name="Ink">Napis.</param>
/// <param name="ActiveInk">Napis na włączonym.</param>
readonly record struct Tone(
    Vector4 Plain,
    Vector4 Over,
    Vector4 Active,
    Vector4 Ink,
    Vector4 ActiveInk)
{
    /// <summary>Pozycja na liście; wybrana ma tylko jaśniejsze tło.</summary>
    public static readonly Tone List = new(
        default, Palette.Fill with { W = 0.04f }, Palette.Fill,
        Palette.Light with { W = 0.75f }, Palette.Light);

    /// <summary>Przełącznik; włączony widać kątem oka.</summary>
    public static readonly Tone Toggle = new(
        default, Palette.Fill, Palette.Light,
        Palette.Light with { W = 0.8f }, Palette.Dark);

    /// <summary>Jeden najważniejszy przycisk na ekranie.</summary>
    public static readonly Tone Main = new(
        Palette.Light, Vector4.One, Palette.Light, Palette.Dark,
        Palette.Dark);
}

/// <summary>
/// Interfejs rysowany od nowa w każdej klatce: wywołanie
/// <see cref="Button"/> rysuje przycisk i od razu mówi, czy go kliknięto.
/// </summary>
/// <remarks>
/// Wymiary są w jednostkach, które rosną razem z oknem, więc układ jest ten
/// sam na laptopie i na dużym ekranie. Mysz i palec to ten sam wskaźnik.
/// </remarks>
/// <example>
/// <code>
/// ui.Begin(controls.Pointer);
/// if (ui.Button(new(30, 30, 180, 32), "Start", Tone.Main)) Launch();
/// ui.End();
/// </code>
/// </example>
sealed class Ui(Renderer renderer)
{
    // Najmniejsze okno, w którym wszystko się mieści, w jednostkach.
    const float SmallestWidth = 1240, SmallestHeight = 720;

    // Końce wskaźnika przy kuli, w radianach od jej góry.
    const float DialLow = 2.27f, DialHigh = 0.87f;

    // Zaokrąglenie przycisków.
    const float Round = 6;

    readonly List<Shape> shapes = [];

    // Miejsca zajęte przez interfejs. Wciśnięcie sprawdza te z poprzedniej
    // klatki, bo ruch kamery liczy się przed rysowaniem.
    readonly List<Area> taken = [];

    // Podpis pola, do którego trafia pisanie, i czy było w tej klatce.
    string? focusedField;
    bool fieldDrawn;

    string typed = "";
    Pointer pointer;
    Vector2 pressedAt;
    bool pressedHere;

    /// <summary>Piksele ekranu na jednostkę.</summary>
    public float Scale => Math.Max(0.5f, Math.Min(
        renderer.Width / SmallestWidth, renderer.Height / SmallestHeight)
        * 0.8f + 0.2f);

    /// <summary>Szerokość ekranu w jednostkach.</summary>
    public float Width => renderer.Width / Scale;

    /// <summary>Wysokość ekranu w jednostkach.</summary>
    public float Height => renderer.Height / Scale;

    /// <summary>
    /// Czy wskaźnik należy teraz do interfejsu, a nie do kamery.
    /// </summary>
    public bool OwnsPointer { get; private set; }

    /// <summary>Czy klawisze trafiają teraz do pola tekstowego.</summary>
    public bool Typing => focusedField != null;

    Vector2 Place => new Vector2(pointer.X, pointer.Y) / Scale;

    /// <summary>
    /// Przyjmuje ruchy wskaźnika i wpisany tekst. Wołać raz na klatkę, przed
    /// kamerą.
    /// </summary>
    public void Begin(in Pointer moved, string? written = null)
    {
        typed = written ?? "";
        // Kliknięcie gdziekolwiek kończy pisanie, a pole, którego już nie
        // widać, nie może dalej zabierać klawiszy.
        if (moved.Pressed || !fieldDrawn) focusedField = null;
        fieldDrawn = false;
        if (pointer.Released) pressedHere = OwnsPointer = false;
        pointer = moved;
        shapes.Clear();
        if (pointer.Pressed)
        {
            pressedAt = Place;
            pressedHere = true;
            OwnsPointer = taken.Exists(area => area.Contains(pressedAt));
        }
        taken.Clear();
    }

    /// <summary>Rysuje wszystko, co zebrało się od Begin.</summary>
    public void End() => renderer.Shapes(shapes);

    void Add(Shape shape, Area area)
    {
        shape.Place =
            new Vector4(area.X, area.Y, area.Width, area.Height) * Scale;
        shapes.Add(shape);
    }

    /// <summary>Prostokąt o rogach zaokrąglonych promieniem round.</summary>
    public void Box(Area area, Vector4 color, float round = 0) =>
        Shade(area, color, Vector4.One, round);

    /// <summary>Prostokąt, który gaśnie ku krawędziom.</summary>
    /// <param name="area">Gdzie.</param>
    /// <param name="color">Kolor.</param>
    /// <param name="kept">
    /// Ile krycia zostaje po lewej (X), po prawej (Y), u góry (Z) i u dołu
    /// (W), 0 do 1.
    /// </param>
    /// <param name="round">Promień rogów.</param>
    public void Shade(
        Area area, Vector4 color, Vector4 kept, float round = 0) =>
        Add(
            new()
            {
                Kind  = ShapeKind.Box,
                Color = color,
                Edge  = kept,
                A     = round * Scale,
            },
            area);

    /// <summary>Wypełnione koło.</summary>
    public void Dot(Vector2 center, float radius, Vector4 color) =>
        Box(Area.Around(center, radius), color, radius);

    /// <summary>To miejsce nie przepuszcza kliknięć.</summary>
    public void Take(Area area) => taken.Add(area);

    /// <summary>
    /// Łuk; kąty w radianach od góry, zgodnie z ruchem wskazówek zegara.
    /// </summary>
    public void Arc(
        Vector2 center,
        float radius,
        float thickness,
        float from,
        float to,
        Vector4 color) =>
        Add(
            new()
            {
                Kind  = ShapeKind.Arc,
                Color = color,
                A     = from,
                B     = to,
                C     = thickness * Scale,
            },
            Area.Around(center, radius));

    /// <summary>Kula sztucznego horyzontu.</summary>
    /// <param name="center">Środek.</param>
    /// <param name="radius">Promień.</param>
    /// <param name="attitude">
    /// Obrót z układu statku do układu miejsca: X wschód, Y północ, Z góra.
    /// </param>
    public void Ball(Vector2 center, float radius, Quaternion attitude)
    {
        Area area = Area.Around(center, radius);
        taken.Add(area);
        Add(
            new()
            {
                Kind  = ShapeKind.Ball,
                Color = Vector4.One,
                Edge  = attitude.AsVector4(),
            },
            area);
    }

    /// <summary>Szerokość napisu w jednostkach ekranu.</summary>
    public static float Measure(string text, float size) =>
        Typeface.Measure(text) * size;

    /// <summary>Napis.</summary>
    /// <param name="text">Treść.</param>
    /// <param name="x">Miejsce, do którego jest wyrównany.</param>
    /// <param name="y">Góra wielkich liter.</param>
    /// <param name="size">Wysokość wielkich liter.</param>
    /// <param name="color">Kolor liniowy.</param>
    /// <param name="align">Do której strony wyrównać.</param>
    /// <param name="shadow">
    /// Cień, 0 do 1; potrzebny tylko na tle nieba i gruntu.
    /// </param>
    /// <returns>Szerokość napisu.</returns>
    public float Text(
        string text,
        float x,
        float y,
        float size,
        Vector4 color,
        Align align = Align.Left,
        float shadow = 0)
    {
        float width = Measure(text, size);
        float shift = align switch
        {
            Align.Center => width / 2,
            Align.Right  => width,
            _            => 0,
        };
        Typeface.Write(
            shapes, text, new Vector2(x - shift, y) * Scale, size * Scale,
            shadow, color);
        return width;
    }

    /// <summary>Czy wskaźnik jest nad tym miejscem.</summary>
    public bool Over(Area area) => area.Contains(Place);

    /// <summary>
    /// Czy kliknięto to miejsce: wskaźnik wciśnięty i puszczony w środku.
    /// </summary>
    public bool Clicked(Area area)
    {
        taken.Add(area);
        return pointer.Released && pressedHere
            && area.Contains(pressedAt) && area.Contains(Place);
    }

    /// <summary>Przycisk z napisem.</summary>
    /// <param name="area">Gdzie.</param>
    /// <param name="label">Napis, od lewej albo na środku.</param>
    /// <param name="tone">Kolory, zależne od tła.</param>
    /// <param name="active">Czy to, co włącza, jest już włączone.</param>
    /// <param name="note">Dopisek z prawej; brak = napis na środku.</param>
    /// <param name="size">Wysokość liter.</param>
    /// <returns>Czy go właśnie kliknięto.</returns>
    public bool Button(
        Area area,
        string label,
        in Tone tone,
        bool active = false,
        string? note = null,
        float size = 9)
    {
        const float margin = 10;
        bool clicked = Plate(area, tone, active, out Vector4 ink);
        float top = area.Center.Y - size / 2;
        if (note == null)
        {
            Text(label, area.Center.X, top, size, ink, Align.Center);
            return clicked;
        }
        const float noteSize = 7.5f;
        Text(label, area.X + margin, top, size, ink);
        Text(
            note, area.Right - margin, area.Center.Y - noteSize / 2,
            noteSize, ink with { W = 0.5f }, Align.Right);
        return clicked;
    }

    /// <summary>Pole tekstowe z podpisem nad nim.</summary>
    /// <param name="area">Gdzie, bez podpisu.</param>
    /// <param name="label">Podpis, inny dla każdego pola na ekranie.</param>
    /// <param name="text">Treść; pisanie ją zmienia.</param>
    /// <param name="longest">Najwięcej znaków.</param>
    public void Field(Area area, string label, ref string text, int longest)
    {
        const float margin = 10, size = 9, labelSize = 7.5f;
        bool focused = focusedField == label;
        Text(label, area.X + margin, area.Y - 15, labelSize, Palette.Muted);
        if (Plate(
            area, Tone.List with { Plain = Tone.List.Over }, focused,
            out Vector4 ink))
            focusedField = label;
        if (focusedField == label) fieldDrawn = true;
        if (focused)
            foreach (char character in typed)
            {
                if (character == '\b') text = text[..^Math.Min(text.Length, 1)];
                else if (text.Length < longest && character >= ' '
                    && Typeface.Knows(character)) text += character;
            }
        float top = area.Center.Y - size / 2;
        float width = Text(text, area.X + margin, top, size, ink);
        if (focused)
            Box(new(area.X + margin + width + 2, top - 3, 1.2f, size + 6),
                Palette.Light);
    }

    /// <summary>Tło przycisku, na którym można narysować cokolwiek.</summary>
    /// <param name="area">Gdzie.</param>
    /// <param name="tone">Kolory, zależne od tła.</param>
    /// <param name="active">Czy to, co włącza, jest już włączone.</param>
    /// <param name="ink">Kolor, który będzie na nim widać.</param>
    /// <returns>Czy go właśnie kliknięto.</returns>
    public bool Plate(
        Area area, in Tone tone, bool active, out Vector4 ink)
    {
        Vector4 color =
            active ? tone.Active : Over(area) ? tone.Over : tone.Plain;
        if (color.W > 0)
            Box(area, color, Math.Min(Round, area.Height / 2));
        ink = active ? tone.ActiveInk : tone.Ink;
        return Clicked(area);
    }

    /// <summary>
    /// Wskaźnik wygięty wzdłuż kuli, od 0 na dole do 1 u góry.
    /// </summary>
    /// <param name="center">Środek łuku.</param>
    /// <param name="radius">Promień łuku.</param>
    /// <param name="side">-1 po lewej stronie, 1 po prawej.</param>
    /// <param name="value">Wartość, 0 do 1.</param>
    /// <param name="color">Kolor wypełnienia.</param>
    public void Dial(
        Vector2 center, float radius, int side, double value, Vector4 color)
    {
        const float thickness = 3;
        float level = DialLow + (DialHigh - DialLow) * (float)value;
        Arc(center, radius, thickness, side * DialLow, side * DialHigh,
            Palette.Fill);
        if (value > 0)
            Arc(center, radius, thickness, side * DialLow, side * level,
                color);
    }

    /// <summary>Lewy wskaźnik, który można przesuwać myszą.</summary>
    /// <returns>Nowa wartość.</returns>
    public double Lever(
        Vector2 center, float radius, double value, Vector4 color)
    {
        const float grip = 10;
        Vector2 pressed = pressedAt - center;
        bool held = pressedHere && pressed.X < 0
            && Math.Abs(pressed.Length() - radius) < grip;
        if (held)
        {
            Vector2 now = Place - center;
            float angle =
                MathF.Acos(-now.Y / MathF.Max(now.Length(), 1));
            value = Math.Clamp(
                (angle - DialLow) / (DialHigh - DialLow), 0, 1);
        }
        Dial(center, radius, -1, value, color);
        return value;
    }
}
