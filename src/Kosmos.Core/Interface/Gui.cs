using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace Kosmos.Interface;

/// <summary>
/// Jedno polecenie rysowania z ImGui; układ jak Command w gui.cpp i początek
/// bloku Push w gui.glsl.
/// </summary>
struct GuiCommand
{
#pragma warning disable CS0649 // wypełnia je gui.cpp
    /// <summary>Widoczny prostokąt: lewo, góra, prawo, dół; piksele.</summary>
    public Vector4 Clip;

    /// <summary>Dane wzoru, zależne od <see cref="Kind"/>.</summary>
    public Vector4 Paint;

    public uint First, Count, Vertices;
    public int Kind;
#pragma warning restore CS0649
}

/// <summary>Klawisze, których używają pola tekstowe.</summary>
[Flags]
public enum EditKeys : ulong
{
#pragma warning disable CS1591 // nazwy mówią wszystko
    None      = 0,
    Left      = 1 << 0,
    Right     = 1 << 1,
    Up        = 1 << 2,
    Down      = 1 << 3,
    Home      = 1 << 4,
    End       = 1 << 5,
    Delete    = 1 << 6,
    Backspace = 1 << 7,
    Enter     = 1 << 8,
    Escape    = 1 << 9,
    Tab       = 1 << 10,
    A         = 1 << 11,
    C         = 1 << 12,
    V         = 1 << 13,
    X         = 1 << 14,
    Z         = 1 << 15,
    Control   = 1 << 16,
    Shift     = 1 << 17,
#pragma warning restore CS1591
}

/// <summary>
/// Dear ImGui wkompilowane w grę: funkcje z gui.cpp. Wymiary w pikselach,
/// kolory jako RGBA po bajcie, tak jak widać je na ekranie.
/// </summary>
static unsafe class Gui
{
    /// <summary>Bok atlasu liter, piksele; jak SIDE w gui.frag.</summary>
    public const int AtlasSide = 2048;

    /// <summary>Rozmiar wierzchołka ImGui, bajty.</summary>
    public const int VertexSize = 20;

    const string Library = "kosmosgui";

    [DllImport(Library)]
    static extern void gui_start();

    [DllImport(Library)]
    static extern int gui_add_font(byte* font, int length, int side);

    [DllImport(Library)]
    static extern void gui_use_font(int number);

    [DllImport(Library)]
    static extern void gui_stop();

    [DllImport(Library)]
    static extern void gui_frame(
        float width, float height, float seconds, float x, float y,
        int pressed, int released, float wheel, ulong keys, char* typed,
        int typedCount);

    [DllImport(Library)]
    static extern int gui_draw(
        byte* vertices, int maxVertices, ushort* indices, int maxIndices,
        GuiCommand* commands, int maxCommands, byte* atlas);

    [DllImport(Library)]
    static extern int gui_typing();

    [DllImport(Library)]
    static extern int gui_knows(uint letter);

    [DllImport(Library)]
    static extern void gui_box(
        float x, float y, float width, float height, uint color,
        float round);

    [DllImport(Library)]
    static extern void gui_shade(
        float x, float y, float width, float height, uint color,
        Vector4* kept);

    [DllImport(Library)]
    static extern void gui_ball(
        float x, float y, float radius, Quaternion* rotation);

    [DllImport(Library)]
    static extern void gui_dot(float x, float y, float radius, uint color);

    [DllImport(Library)]
    static extern void gui_line(
        float x1, float y1, float x2, float y2, float thickness,
        uint color);

    [DllImport(Library)]
    static extern void gui_arc(
        float x, float y, float radius, float from, float to,
        float thickness, uint color);

    [DllImport(Library)]
    static extern float gui_measure(byte* text, int length, float size);

    [DllImport(Library)]
    static extern void gui_text(
        float x, float y, float size, uint color, byte* text, int length);

    [DllImport(Library)]
    static extern int gui_button(
        int id, float x, float y, float width, float height);

    [DllImport(Library)]
    static extern void gui_field(
        int id, float x, float y, float width, float height, float size,
        float margin, float round, uint* colors, byte* text, int capacity);

    [DllImport(Library)]
    static extern float gui_scroll_begin(
        int id, float x, float y, float width, float height, float content,
        float focus, uint bar);

    [DllImport(Library)]
    static extern void gui_scroll_end();

    /// <summary>Czy klawisze trafiają teraz do pola tekstowego.</summary>
    public static bool Typing => gui_typing() != 0;

    /// <summary>Uruchamia ImGui z podanymi krojami pisma.</summary>
    /// <exception cref="InvalidDataException">Zepsuty font.</exception>
    public static void Start(IEnumerable<byte[]> fonts)
    {
        gui_start();
        foreach (byte[] font in fonts)
            fixed (byte* first = font)
                if (gui_add_font(first, font.Length, AtlasSide) == 0)
                    throw new InvalidDataException("Broken font file.");
    }

    /// <summary>Zwalnia ImGui.</summary>
    public static void Stop() => gui_stop();

    /// <summary>Wybiera krój o numerze z <see cref="Start"/>.</summary>
    public static void UseFont(int number) => gui_use_font(number);

    /// <summary>Zaczyna klatkę.</summary>
    /// <param name="size">Rozmiar ekranu.</param>
    /// <param name="seconds">Czas od poprzedniej.</param>
    /// <param name="pointer">Mysz albo palec.</param>
    /// <param name="wheel">Obrót kółka, ząbki.</param>
    /// <param name="keys">Wciśnięte klawisze.</param>
    /// <param name="typed">Wpisane znaki.</param>
    public static void Frame(
        Vector2 size, float seconds, in Pointer pointer, float wheel,
        EditKeys keys, string typed)
    {
        fixed (char* first = typed)
            gui_frame(
                size.X, size.Y, Math.Max(seconds, 1e-4f), pointer.X,
                pointer.Y, pointer.Pressed ? 1 : 0,
                pointer.Released ? 1 : 0, wheel, (ulong)keys, first,
                typed.Length);
    }

    /// <summary>Kończy klatkę i oddaje trójkąty karcie.</summary>
    /// <param name="vertices">Miejsce na wierzchołki.</param>
    /// <param name="indices">Miejsce na numery wierzchołków.</param>
    /// <param name="commands">Miejsce na polecenia.</param>
    /// <param name="atlas">Atlas liter, bajt na piksel.</param>
    /// <returns>Liczba poleceń.</returns>
    public static int Draw(
        Span<byte> vertices, Span<ushort> indices,
        Span<GuiCommand> commands, Span<byte> atlas)
    {
        if (atlas.Length < AtlasSide * AtlasSide)
            throw new ArgumentException("The atlas is too small.",
                nameof(atlas));
        fixed (byte* corners = vertices, letters = atlas)
        fixed (ushort* numbers = indices)
        fixed (GuiCommand* list = commands)
            return gui_draw(
                corners, vertices.Length / VertexSize, numbers,
                indices.Length, list, commands.Length, letters);
    }

    /// <summary>Czy wybrany krój ma ten znak.</summary>
    public static bool Knows(char letter) => gui_knows(letter) != 0;

    /// <summary>Prostokąt o rogach zaokrąglonych promieniem round.</summary>
    public static void Box(Area area, Vector4 color, float round) =>
        gui_box(
            area.X, area.Y, area.Width, area.Height, Packed(color), round);

    /// <summary>Prostokąt gasnący ku krawędziom, jak Ui.Shade.</summary>
    public static void Shade(Area area, Vector4 color, Vector4 kept) =>
        gui_shade(
            area.X, area.Y, area.Width, area.Height, Packed(color), &kept);

    /// <summary>Kula sztucznego horyzontu.</summary>
    public static void Ball(
        Vector2 center, float radius, Quaternion rotation) =>
        gui_ball(center.X, center.Y, radius, &rotation);

    /// <summary>Wypełnione koło.</summary>
    public static void Dot(Vector2 center, float radius, Vector4 color) =>
        gui_dot(center.X, center.Y, radius, Packed(color));

    /// <summary>Odcinek.</summary>
    public static void Line(
        Vector2 from, Vector2 to, float thickness, Vector4 color) =>
        gui_line(from.X, from.Y, to.X, to.Y, thickness, Packed(color));

    /// <summary>Łuk; kąty w radianach od góry, w prawo.</summary>
    public static void Arc(
        Vector2 center, float radius, float from, float to,
        float thickness, Vector4 color)
    {
        const float top = MathF.PI / 2;     // ImGui liczy od osi X
        gui_arc(
            center.X, center.Y, radius, Math.Min(from, to) - top,
            Math.Max(from, to) - top, thickness, Packed(color));
    }

    /// <summary>Szerokość napisu; size to pełna wysokość pisma.</summary>
    public static float Measure(string text, float size)
    {
        Span<byte> bytes = stackalloc byte[MaxBytes(text)];
        int length = Encoding.UTF8.GetBytes(text, bytes);
        fixed (byte* first = bytes) return gui_measure(first, length, size);
    }

    /// <summary>Napis od lewego górnego rogu wiersza.</summary>
    public static void Text(
        string text, Vector2 corner, float size, Vector4 color)
    {
        Span<byte> bytes = stackalloc byte[MaxBytes(text)];
        int length = Encoding.UTF8.GetBytes(text, bytes);
        fixed (byte* first = bytes)
            gui_text(
                corner.X, corner.Y, size, Packed(color), first, length);
    }

    // Z zapasem na pusty napis, bo fixed dałoby wtedy null.
    static int MaxBytes(string text) =>
        Encoding.UTF8.GetMaxByteCount(text.Length) + 1;

    /// <summary>Niewidoczny przycisk.</summary>
    public static (bool Over, bool Clicked) Button(int id, Area area)
    {
        int state = gui_button(
            id, area.X, area.Y, Math.Max(area.Width, 1),
            Math.Max(area.Height, 1));
        return ((state & 1) != 0, (state & 2) != 0);
    }

    /// <summary>Pole tekstowe ze schowkiem i zaznaczaniem.</summary>
    /// <param name="id">Numer inny niż w reszcie ekranu.</param>
    /// <param name="area">Gdzie.</param>
    /// <param name="size">Pełna wysokość pisma.</param>
    /// <param name="margin">Odstęp napisu od brzegu.</param>
    /// <param name="round">Promień rogów.</param>
    /// <param name="tone">Kolory.</param>
    /// <param name="text">Treść; pisanie ją zmienia.</param>
    /// <param name="longest">Najwięcej znaków.</param>
    public static void Field(
        int id, Area area, float size, float margin, float round,
        in Tone tone, ref string text, int longest)
    {
        int capacity = Encoding.UTF8.GetMaxByteCount(longest) + 1;
        Span<byte> bytes = stackalloc byte[capacity];
        bytes.Clear();
        Encoding.UTF8.TryGetBytes(text, bytes[..^1], out _);
        uint* colors = stackalloc uint[]
        {
            Packed(tone.Plain), Packed(tone.Over), Packed(tone.Active),
            Packed(tone.ActiveInk), Packed(tone.Ink with { W = 0.3f }),
        };
        fixed (byte* first = bytes)
            gui_field(
                id, area.X, area.Y, area.Width, area.Height, size, margin,
                round, colors, first, capacity);
        string written =
            Encoding.UTF8.GetString(bytes[..bytes.IndexOf((byte)0)]);
        text = written.Length > longest ? written[..longest] : written;
    }

    /// <summary>Zaczyna przewijany obszar.</summary>
    /// <param name="id">Numer inny niż w reszcie ekranu.</param>
    /// <param name="area">Widoczna część.</param>
    /// <param name="content">Wysokość całej treści.</param>
    /// <param name="focus">
    /// Miejsce treści, które ma być widać; brak = zostaje, jak jest.
    /// </param>
    /// <param name="bar">Kolor paska.</param>
    /// <returns>O ile treść jest przesunięta w górę.</returns>
    public static float BeginScroll(
        int id, Area area, float content, float? focus, Vector4 bar) =>
        gui_scroll_begin(
            id, area.X, area.Y, area.Width, area.Height, content,
            focus ?? -1, Packed(bar));

    /// <summary>Kończy przewijany obszar.</summary>
    public static void EndScroll() => gui_scroll_end();

    // Kolory gry są liniowe, a ImGui chce takich, jak widać na ekranie.
    static uint Packed(Vector4 color) =>
        Byte(Shown(color.X)) | Byte(Shown(color.Y)) << 8
        | Byte(Shown(color.Z)) << 16 | Byte(color.W) << 24;

    static uint Byte(float value) =>
        (uint)(Math.Clamp(value, 0, 1) * 255 + 0.5f);

    static float Shown(float value) => value <= 0.0031308f
        ? 12.92f * value
        : 1.055f * MathF.Pow(value, 1 / 2.4f) - 0.055f;
}
