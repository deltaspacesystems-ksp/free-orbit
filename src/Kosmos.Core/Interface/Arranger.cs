using System.Numerics;

namespace Kosmos.Interface;

/// <summary>
/// Stawia przyrządy tam, gdzie chce gracz, a w trybie układania pozwala je
/// przeciągać i powiększać za prawy dolny róg.
/// </summary>
/// <example>
/// <code>
/// arranger.Enter("Orbita", home);
/// DrawOrbit();                        // jak gdyby stała w home
/// arranger.Leave();
/// </code>
/// </example>
sealed class Arranger(Ui ui, Layout layout)
{
    const float Grip = 16, GripMark = 7, NameSize = 7.5f;

    // Przeniesiony przyrząd stoi poza przyciemnionym brzegiem ekranu.
    const float MovedShadow = 0.7f;

    readonly record struct Hold(string Name, Spot Start, bool Resizing);

    Hold? held;
    string current = "";
    Area home;

    /// <summary>Czy trwa układanie; przyrządy wtedy nie działają.</summary>
    public bool Open { get; set; }

    /// <summary>Zaczyna przyrząd o domyślnym obszarze area.</summary>
    public void Enter(string name, Area area)
    {
        // Ramka i wskaźnik są w jednostkach ekranu, a nie poprzedniego
        // przyrządu.
        Leave();
        (current, home) = (name, area);
        if (Open) FollowPointer();
        Spot spot = Fitted(layout[name]);
        if (Open) DrawFrame(spot.Of(home));
        ui.Move(
            new Vector2(
                home.X * (1 - spot.Size) + spot.X,
                home.Y * (1 - spot.Size) + spot.Y),
            spot.Size,
            spot == Spot.Home ? 0 : MovedShadow,
            live: !Open);
    }

    /// <summary>Kończy przyrząd; dalsze rysowanie jest zwykłe.</summary>
    public void Leave() => ui.Move(Vector2.Zero, 1, 0, live: true);

    Spot Fitted(Spot spot) => spot.Fitted(home, ui.Width, ui.Height);

    void FollowPointer()
    {
        Spot spot = Fitted(layout[current]);
        Area area = spot.Of(home);
        if (ui.Pull is not { } pull)
        {
            held = null;
            return;
        }
        if (held == null && ui.Grabbed(area))
            held = new(current, spot, ui.Over(Corner(area)));
        if (held is not { } hold || hold.Name != current) return;

        Spot start = hold.Start;
        layout[current] = Fitted(hold.Resizing
            ? start with { Size = start.Size + Growth(pull) }
            : start with { X = start.X + pull.X, Y = start.Y + pull.Y });
    }

    // Wielkość idzie za wskaźnikiem wzdłuż przekątnej przyrządu.
    float Growth(Vector2 pull)
    {
        var diagonal = new Vector2(home.Width, home.Height);
        return Vector2.Dot(pull, diagonal) / diagonal.LengthSquared();
    }

    static Area Corner(Area area) =>
        new(area.Right - Grip, area.Bottom - Grip, Grip, Grip);

    void DrawFrame(Area area)
    {
        bool active = held is { } hold
            ? hold.Name == current
            : ui.Over(area);
        ui.Take(area);
        ui.Box(area, Palette.Fill with { W = active ? 0.2f : 0.09f }, 6);
        ui.Box(
            new(area.Right - GripMark - 4, area.Bottom - GripMark - 4,
                GripMark, GripMark),
            Palette.Light with { W = active ? 1 : 0.5f }, 2);
        // Nad przyrządem przy samej górze ekranu nie ma miejsca.
        float name = area.Y < 20 ? area.Bottom + 5 : area.Y - 12;
        ui.Text(
            current, area.X + 2, name, NameSize, Palette.Light,
            shadow: 0.7f);
    }
}
