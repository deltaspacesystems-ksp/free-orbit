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
/// Interfejs na Dear ImGui, rysowany od nowa w każdej klatce: wywołanie
/// <see cref="Button"/> rysuje przycisk i od razu mówi, czy go kliknięto.
/// </summary>
/// <remarks>
/// Wymiary są w jednostkach, które rosną razem z oknem, więc układ jest ten
/// sam na laptopie i na dużym ekranie. Mysz i palec to ten sam wskaźnik.
/// </remarks>
/// <example>
/// <code>
/// ui.Begin(controls, seconds);
/// if (ui.Button(new(30, 30, 180, 32), "Start", Tone.Main)) Launch();
/// ui.End();
/// </code>
/// </example>
sealed class Ui
{
    // Najmniejsze okno, w którym wszystko się mieści, w jednostkach.
    const float SmallestWidth = 1240, SmallestHeight = 720;

    // Tyle miejsca musi zostać po powiększeniu.
    const float TightWidth = 1110, TightHeight = 560;

    // Końce wskaźnika przy kuli, w radianach od jej góry.
    const float DialLow = 2.27f, DialHigh = 0.87f;

    // Zaokrąglenie przycisków.
    const float Round = 6;

    // Kąty, pod którymi leżą kopie napisu udające jego miękki cień.
    static readonly Vector2[] Around =
    [
        new(1, 0), new(0.7f, 0.7f), new(0, 1), new(-0.7f, 0.7f),
        new(-1, 0), new(-0.7f, -0.7f), new(0, -1), new(0.7f, -0.7f),
    ];

    readonly Renderer renderer;

    // Miejsca zajęte przez interfejs. Wciśnięcie sprawdza te z poprzedniej
    // klatki, bo ruch kamery liczy się przed rysowaniem.
    readonly List<Area> taken = [];

    Pointer pointer;
    Vector2 pressedAt;      // w jednostkach ekranu, bez przesunięcia
    bool pressedHere;

    // Przesunięcie i powiększenie tego, co jest teraz rysowane.
    Vector2 shift;
    float zoom = 1, leastShadow;
    bool live = true;

    /// <summary>Uruchamia ImGui dla ekranu tego renderera.</summary>
    public Ui(Renderer renderer)
    {
        this.renderer = renderer;
        Gui.Start(Typeface.All.Select(face => face.Read()));
    }

    /// <summary>Krój pisma; zmiana działa od następnej klatki.</summary>
    public Typeface Face { get; set; } = Typeface.All[0];

    /// <summary>Powiększenie wybrane przez gracza, 1 = zwykłe.</summary>
    public float Size { get; set; } = 1;

    /// <summary>
    /// Pas po lewej i po prawej, w którym nic nie może stać, bo jest tam
    /// wyspa z kamerą albo zaokrąglony róg, piksele.
    /// </summary>
    public float Inset { get; set; }

    /// <summary>Czy gra się palcami; nie ma wtedy klawiszy.</summary>
    public bool ByTouch { get; set; }

    float Free => renderer.Width - 2 * Inset;

    /// <summary>Piksele ekranu na jednostkę.</summary>
    public float Scale => Math.Max(0.5f, Math.Min(
        (Math.Min(
            renderer.Width / SmallestWidth,
            renderer.Height / SmallestHeight) * 0.8f + 0.2f) * Size,
        // Bardziej już nie można, bo przyrządy weszłyby na siebie.
        Math.Min(Free / TightWidth, renderer.Height / TightHeight)));

    /// <summary>
    /// Szerokość ekranu w jednostkach, bez pasów <see cref="Inset"/>.
    /// </summary>
    public float Width => Free / Scale;

    /// <summary>Wysokość ekranu w jednostkach.</summary>
    public float Height => renderer.Height / Scale;

    /// <summary>
    /// Czy wskaźnik należy teraz do interfejsu, a nie do kamery.
    /// </summary>
    public bool OwnsPointer { get; private set; }

    /// <summary>Czy kółko myszy jest nad interfejsem.</summary>
    public bool OwnsWheel { get; private set; }

    /// <summary>Czy klawisze trafiają teraz do pola tekstowego.</summary>
    public static bool Typing => Gui.Typing;

    /// <summary>
    /// Czy w tej klatce zapytano prawym przyciskiem o coś poza interfejsem.
    /// </summary>
    public bool Asked => pointer.Asked && !OwnsWheel;

    /// <summary>Czy wciśnięto przycisk poza interfejsem.</summary>
    public bool PressedOutside => pointer.Pressed && !OwnsPointer;

    /// <summary>Wskaźnik w jednostkach ekranu.</summary>
    public Vector2 Hand => OnScreen;

    /// <summary>
    /// Ile wskaźnik przesunął się od wciśnięcia; brak = nic nie jest
    /// wciśnięte.
    /// </summary>
    public Vector2? Pull => pressedHere ? OnScreen - pressedAt : null;

    /// <summary>Czy właśnie w tej klatce wciśnięto to miejsce.</summary>
    public bool Grabbed(Area area) => pointer.Pressed && Over(area);

    Vector2 OnScreen => new Vector2(pointer.X - Inset, pointer.Y) / Scale;

    /// <summary>
    /// Miejsce w jednostkach z ułamka całego ekranu, 0 do 1 od lewego
    /// górnego rogu.
    /// </summary>
    public Vector2 FromScreen(Vector2 part) => new(
        (part.X * renderer.Width - Inset) / Scale, part.Y * Height);

    /// <summary>Odwrotność <see cref="FromScreen"/>.</summary>
    public Vector2 ToScreen(Vector2 place) => new(
        (place.X * Scale + Inset) / renderer.Width, place.Y / Height);

    Vector2 Place => Local(OnScreen);

    Vector2 Local(Vector2 onScreen) => (onScreen - shift) / zoom;

    // Piksele na jednostkę tego, co jest teraz rysowane.
    float Unit => Scale * zoom;

    /// <summary>
    /// Przesuwa i powiększa wszystko, co będzie narysowane dalej, razem
    /// z miejscami do klikania.
    /// </summary>
    /// <param name="by">Gdzie na ekranie trafia punkt (0, 0).</param>
    /// <param name="size">Powiększenie.</param>
    /// <param name="shadow">Najsłabszy cień pod napisami, 0 do 1.</param>
    /// <param name="live">Czy przyciski reagują na wskaźnik.</param>
    public void Move(Vector2 by, float size, float shadow, bool live) =>
        (shift, zoom, leastShadow, this.live) = (by, size, shadow, live);

    /// <summary>
    /// Przyjmuje ruchy wskaźnika i klawisze. Wołać raz na klatkę, przed
    /// kamerą.
    /// </summary>
    public void Begin(in Controls controls, float seconds)
    {
        if (pointer.Released) pressedHere = OwnsPointer = false;
        pointer = controls.Pointer;
        Gui.UseFont(Array.IndexOf(Typeface.All, Face));
        Gui.Frame(
            new(renderer.Width, renderer.Height), seconds, pointer,
            controls.Zoom, controls.Editing, controls.Typed ?? "");
        OwnsWheel = taken.Exists(area => area.Contains(OnScreen));
        if (pointer.Pressed)
        {
            pressedAt = OnScreen;
            pressedHere = true;
            OwnsPointer = taken.Exists(area => area.Contains(pressedAt));
        }
        taken.Clear();
    }

    /// <summary>Rysuje wszystko, co zebrało się od Begin.</summary>
    public void End() => renderer.Interface();

    // Miejsce na ekranie w pikselach.
    Area Pixels(Area area)
    {
        area = Moved(area);
        return new(
            area.X * Scale + Inset, area.Y * Scale, area.Width * Scale,
            area.Height * Scale);
    }

    Vector2 Pixels(Vector2 point) =>
        (point * zoom + shift) * Scale + new Vector2(Inset, 0);

    // Tło przy krawędzi sięga aż do niej, także pod wyspą z kamerą.
    Area ToEdges(Area area)
    {
        float aside = Inset / Scale;
        float left = area.X <= 0 ? area.X - aside : area.X;
        float right =
            area.Right >= Width - 0.5f ? area.Right + aside : area.Right;
        return area with { X = left, Width = right - left };
    }

    Area Moved(Area area) => new(
        area.X * zoom + shift.X, area.Y * zoom + shift.Y,
        area.Width * zoom, area.Height * zoom);

    /// <summary>Prostokąt o rogach zaokrąglonych promieniem round.</summary>
    public void Box(Area area, Vector4 color, float round = 0) =>
        Gui.Box(Pixels(area), color, round * Unit);

    /// <summary>Prostokąt, który gaśnie ku krawędziom.</summary>
    /// <param name="area">Gdzie.</param>
    /// <param name="color">Kolor.</param>
    /// <param name="kept">
    /// Ile krycia zostaje po lewej (X), po prawej (Y), u góry (Z) i u dołu
    /// (W), 0 do 1; więcej niż 1 gaśnie dopiero dalej od krawędzi.
    /// </param>
    public void Shade(Area area, Vector4 color, Vector4 kept) =>
        Gui.Shade(Pixels(ToEdges(area)), color, kept);

    /// <summary>Wypełnione koło.</summary>
    public void Dot(Vector2 center, float radius, Vector4 color) =>
        Gui.Dot(Pixels(center), radius * Unit, color);

    /// <summary>To miejsce nie przepuszcza kliknięć.</summary>
    public void Take(Area area) => taken.Add(Moved(ToEdges(area)));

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
        Gui.Arc(
            Pixels(center), (radius - thickness / 2) * Unit, from, to,
            thickness * Unit, color);

    /// <summary>Kula sztucznego horyzontu.</summary>
    /// <param name="center">Środek.</param>
    /// <param name="radius">Promień.</param>
    /// <param name="attitude">
    /// Obrót z układu statku do układu miejsca: X wschód, Y północ, Z góra.
    /// </param>
    public void Ball(Vector2 center, float radius, Quaternion attitude)
    {
        Take(Area.Around(center, radius));
        Gui.Ball(Pixels(center), radius * Unit, attitude);
    }

    /// <summary>Szerokość napisu w jednostkach ekranu.</summary>
    public float Measure(string text, float size) => Icons.Has(text)
        ? size
        : Gui.Measure(text, size * Unit * Face.Line) / Unit;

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
        float before = align switch
        {
            Align.Center => width / 2,
            Align.Right  => width,
            _            => 0,
        };
        Vector2 corner = Pixels(new Vector2(x - before, y));
        shadow = Math.Max(shadow, leastShadow) * color.W;
        if (Icons.Has(text)) DrawIcon(text, corner, size, color, shadow);
        else DrawText(text, corner, size, color, shadow);
        return width;
    }

    void DrawIcon(
        string icon, Vector2 corner, float size, Vector4 color,
        float shadow)
    {
        if (shadow > 0)
            Icons.Draw(
                icon, corner, size * Unit, 2,
                new(0, 0, 0, 0.6f * shadow));
        Icons.Draw(icon, corner, size * Unit, 0, color);
    }

    void DrawText(
        string text, Vector2 corner, float size, Vector4 color,
        float shadow)
    {
        float full = size * Unit * Face.Line;
        corner.Y -= size * Unit * Face.Above;
        // Pismo na granicy pikseli, bo inaczej poziome kreski szarzeją.
        corner = new(MathF.Round(corner.X), MathF.Round(corner.Y));
        if (shadow > 0)
            foreach (Vector2 side in Around)
                Gui.Text(
                    text, corner + side * (1 + 0.04f * full), full,
                    new(0, 0, 0, 0.22f * shadow));
        Gui.Text(text, corner, full, color);
    }

    /// <summary>Czy wskaźnik jest nad tym miejscem.</summary>
    public bool Over(Area area) => live && area.Contains(Place);

    /// <summary>
    /// Czy kliknięto to miejsce: wskaźnik wciśnięty i puszczony w środku.
    /// </summary>
    /// <param name="area">Gdzie.</param>
    /// <param name="name">
    /// Nazwa, inna niż pozostałe; potrzebna temu, co samo się rusza.
    /// </param>
    public bool Clicked(Area area, string? name = null)
    {
        Take(area);
        int id = name?.GetHashCode() ?? HashCode.Combine(area.X, area.Y);
        return live && Gui.Button(id, Pixels(area)).Clicked;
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
        Text(label, area.X + margin, area.Y - 15, labelSize, Palette.Muted);
        Take(area);
        Gui.Field(
            label.GetHashCode(), Pixels(area), size * Unit * Face.Line,
            margin * Unit, Round * Unit,
            Tone.List with { Plain = Tone.List.Over }, ref text, longest);
    }

    /// <summary>
    /// Przewijany obszar: w środku rysuje się tak samo jak poza nim, a co
    /// wystaje, jest ucięte.
    /// </summary>
    /// <param name="name">Nazwa, inna niż pozostałe.</param>
    /// <param name="area">Widoczna część.</param>
    /// <param name="content">Wysokość całej treści.</param>
    /// <param name="focus">
    /// Miejsce treści, które ma być widać; brak = zostaje, jak jest.
    /// </param>
    /// <param name="draw">
    /// Rysuje treść od podanego y, zależnego od przewinięcia.
    /// </param>
    public void Scroll(
        string name, Area area, float content, float? focus,
        Action<float> draw)
    {
        float scrolled = Gui.BeginScroll(
            name.GetHashCode(), Pixels(area), content * Unit, focus * Unit,
            Palette.Light with { W = 0.2f });
        draw(area.Y - scrolled / Unit);
        Gui.EndScroll();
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
        Vector2 pressed = Local(pressedAt) - center;
        bool held = live && pressedHere && pressed.X < 0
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
