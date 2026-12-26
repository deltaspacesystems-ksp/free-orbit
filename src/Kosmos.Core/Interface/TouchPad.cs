using System.Numerics;
using Kosmos.Desktop;

namespace Kosmos.Interface;

/// <summary>Co stało się z palcem.</summary>
public enum TouchPhase
{
    /// <summary>Dotknął ekranu.</summary>
    Down,

    /// <summary>Przesunął się.</summary>
    Moved,

    /// <summary>Oderwał się od ekranu albo system przerwał dotyk.</summary>
    Up,
}

/// <summary>
/// Sterowanie palcami. W locie na ekranie są drążek, obrót, ciąg i odrzucanie
/// członu, a w ostatnim członie spadochron. Palec poza nimi klika interfejs i obraca kamerę, dwa przybliżają,
/// a przytrzymany pyta o część jak prawy przycisk myszy.
/// </summary>
/// <remarks>
/// Każdy palec do oderwania należy do tego, czego dotknął najpierw, więc
/// można naraz sterować i zmieniać ciąg.
/// </remarks>
/// <param name="input">Dokąd trafiają kliknięcia i ruchy kamery.</param>
public sealed class TouchPad(PlayerInput input)
{
    // Wymiary w jednostkach interfejsu.
    const float StickReach = 72, KnobRadius = 26, ButtonRadius = 27;
    const float SliderHeight = 190, SliderWidth = 44;
    const float Margin = 34;

    const double HoldTime = 0.45;       // s
    const float HoldSlack = 14;         // piksele

    // Rozsunięcie palców dwa razy przybliża tak, jak tyle ząbków kółka.
    const float NotchesPerDouble = 6;

    enum Part
    {
        Free,
        Stick,
        RollLeft,
        RollRight,
        Slider,
        Stage,
        Chutes,
    }

    sealed class Finger(Part part, Vector2 place)
    {
        public readonly Part Part = part;
        public readonly Vector2 Start = place;
        public Vector2 Place = place;
        public double Age;
        public bool Wandered, Asked;
    }

    readonly Dictionary<long, Finger> fingers = [];
    float width = 1240, height = 720, scale = 1, inset;
    bool chutes;            // czy pokazać przycisk spadochronu
    float apart;            // odległość dwóch palców, piksele; 0 = nie ma

    /// <summary>Czy gracz pisze w polu tekstowym.</summary>
    public static bool Typing => Ui.Typing;

    /// <summary>Czy przyrządy są na ekranie; ustawia gra.</summary>
    internal bool Shown { get; private set; }

    Vector2 StickCenter =>
        new(Margin + StickReach + 24, height - 176 - StickReach);

    Vector2 RollCenter(int side) => StickCenter
        + new Vector2(side * 62, -StickReach - ButtonRadius - 16);

    Vector2 StageCenter =>
        new(width - Margin - SliderWidth - 62, height - 200);

    Vector2 ChutesCenter => StageCenter - new Vector2(0, 84);

    Area Slider => new(
        width - Margin - SliderWidth, height - 128 - SliderHeight,
        SliderWidth, SliderHeight);

    // Miejsce palca w jednostkach interfejsu.
    Vector2 InUnits(Vector2 pixels) =>
        (pixels - new Vector2(inset, 0)) / scale;

    /// <summary>Przyjmuje ruch jednego palca.</summary>
    /// <param name="finger">Numer palca, ten sam aż do oderwania.</param>
    /// <param name="phase">Co się stało.</param>
    /// <param name="x">Piksele od lewej.</param>
    /// <param name="y">Piksele od góry.</param>
    public void Touch(long finger, TouchPhase phase, float x, float y)
    {
        var place = new Vector2(x, y);
        if (phase == TouchPhase.Down) Put(finger, place);
        else if (fingers.TryGetValue(finger, out Finger? known))
        {
            if (phase == TouchPhase.Moved) Move(known, place);
            else Lift(finger, known);
        }
    }

    /// <summary>Odrywa wszystkie palce, bo gra zeszła z ekranu.</summary>
    public void Forget()
    {
        foreach (var (number, finger) in fingers.ToArray())
            Lift(number, finger);
    }

    Finger[] Free =>
        [.. fingers.Values.Where(finger => finger.Part == Part.Free)];

    void Put(long number, Vector2 place)
    {
        Part part = Shown ? PartAt(InUnits(place)) : Part.Free;
        fingers[number] = new(part, place);
        if (part == Part.Stage) input.Order(Command.Stage);
        if (part == Part.Chutes) input.Order(Command.Chutes);
        if (part != Part.Free) return;
        Finger[] free = Free;
        if (free.Length == 1)
        {
            input.MovePointer((int)place.X, (int)place.Y, dragging: false);
            input.PressPointer();
        }
        else if (free.Length == 2)
        {
            apart = Vector2.Distance(free[0].Place, free[1].Place);
            input.ReleasePointer();
        }
    }

    void Move(Finger finger, Vector2 place)
    {
        finger.Place = place;
        finger.Wandered |=
            Vector2.Distance(place, finger.Start) > HoldSlack;
        if (finger.Part != Part.Free) return;
        Finger[] free = Free;
        if (free.Length == 1)
        {
            // Drobne drżenie palca nie ma ruszać kamery.
            if (finger.Wandered)
                input.MovePointer((int)place.X, (int)place.Y, dragging: true);
        }
        else if (free.Length == 2)
        {
            float now = Vector2.Distance(free[0].Place, free[1].Place);
            if (apart > 1 && now > 1)
                input.Scroll(NotchesPerDouble * MathF.Log2(now / apart));
            apart = now;
        }
    }

    void Lift(long number, Finger finger)
    {
        fingers.Remove(number);
        if (finger.Part != Part.Free) return;
        Finger[] left = Free;
        if (left.Length == 0) input.ReleasePointer();
        // Po szczypaniu kamera nie ma skoczyć do drugiego palca.
        else if (left.Length == 1)
            input.MovePointer(
                (int)left[0].Place.X, (int)left[0].Place.Y, dragging: false);
    }

    Part PartAt(Vector2 place)
    {
        const float loose = 1.25f;      // palec trafia gorzej niż mysz
        bool Near(Vector2 center, float radius) =>
            Vector2.Distance(place, center) < radius * loose;
        return Near(StickCenter, StickReach) ? Part.Stick
            : Near(RollCenter(-1), ButtonRadius) ? Part.RollLeft
            : Near(RollCenter(1), ButtonRadius) ? Part.RollRight
            : Near(StageCenter, ButtonRadius * 1.3f) ? Part.Stage
            : chutes && Near(ChutesCenter, ButtonRadius * 1.3f)
                ? Part.Chutes
            : Slider.Inset(-10).Contains(place) ? Part.Slider
            : Part.Free;
    }

    Finger? On(Part part) =>
        fingers.Values.FirstOrDefault(finger => finger.Part == part);

    // Wychylenie drążka, -1..1 na obu osiach; x w prawo, y w dół.
    Vector2 Tilt
    {
        get
        {
            if (On(Part.Stick) is not { } finger) return default;
            Vector2 pull =
                (InUnits(finger.Place) - StickCenter) / StickReach;
            return pull.Length() > 1 ? Vector2.Normalize(pull) : pull;
        }
    }

    /// <summary>
    /// Dokłada palce do sterowania tej klatki. Wołać raz na klatkę.
    /// </summary>
    /// <param name="controls">Sterowanie z klawiatury i wskaźnika.</param>
    /// <param name="seconds">Czas od poprzedniej klatki.</param>
    internal Controls AddTo(in Controls controls, float seconds)
    {
        AskWhenHeld(seconds);
        if (!Shown) return controls;
        Vector2 tilt = Tilt;
        float roll = (On(Part.RollLeft) != null ? 1 : 0)
            - (On(Part.RollRight) != null ? 1 : 0);
        return controls with
        {
            Steer = Vector3.Clamp(
                controls.Steer + new Vector3(tilt.Y, roll, -tilt.X),
                -Vector3.One, Vector3.One),
            ThrottleAt = On(Part.Slider) is { } finger
                ? Math.Clamp(
                    (Slider.Bottom - 12 - InUnits(finger.Place).Y)
                        / (SliderHeight - 24), 0, 1)
                : null,
        };
    }

    void AskWhenHeld(float seconds)
    {
        Finger[] free = Free;
        foreach (Finger finger in free) finger.Age += seconds;
        if (free is not [{ Wandered: false, Asked: false } held]
            || held.Age < HoldTime) return;
        held.Asked = true;
        input.PressSecond();
        input.ReleaseSecond();
    }

    /// <summary>Rysuje przyrządy; poza lotem nie ma ich wcale.</summary>
    /// <param name="ui">Interfejs, na którym rysuje.</param>
    /// <param name="flying">Czy gracz steruje rakietą.</param>
    /// <param name="throttle">Ciąg, 0 do 1.</param>
    /// <param name="chutes">Czy jest jeszcze spadochron do otwarcia.</param>
    internal void Draw(Ui ui, bool flying, double throttle, bool chutes)
    {
        this.chutes = chutes;
        (width, height, scale, inset) =
            (ui.Width, ui.Height, ui.Scale, ui.Inset);
        Shown = flying;
        if (!flying) return;
        Vector4 glass = Palette.Light with { W = 0.10f };
        Vector4 rim = Palette.Light with { W = 0.28f };
        Vector4 knob = Palette.Light with { W = 0.75f };

        Ring(ui, StickCenter, StickReach, glass, rim);
        ui.Dot(StickCenter + Tilt * StickReach, KnobRadius, knob);

        Round(ui, RollCenter(-1), Part.RollLeft, "Q");
        Round(ui, RollCenter(1), Part.RollRight, "E");

        ui.Take(Slider);
        ui.Box(Slider, glass, SliderWidth / 2);
        float level = (float)throttle * (SliderHeight - SliderWidth);
        ui.Box(
            new(
                Slider.X, Slider.Bottom - SliderWidth - level,
                SliderWidth, SliderWidth + level),
            Palette.Light with { W = 0.22f }, SliderWidth / 2);
        ui.Dot(
            new(Slider.Center.X, Slider.Bottom - SliderWidth / 2 - level),
            SliderWidth / 2 - 5, knob);
        ui.Text(
            $"{throttle * 100:F0}%", Slider.Center.X, Slider.Y - 18, 8.5f,
            Palette.Light, Align.Center, shadow: 0.5f);

        Round(ui, StageCenter, Part.Stage, "Człon", 1.3f);
        if (chutes)
            Round(ui, ChutesCenter, Part.Chutes, "Spadochron", 1.3f);

        void Round(
            Ui on, Vector2 center, Part part, string label, float size = 1)
        {
            bool held = On(part) != null;
            Ring(on, center, ButtonRadius * size, held ? rim : glass, rim);
            on.Text(
                label, center.X, center.Y - 5,
                label.Length > 6 ? 7 : 9, Palette.Light,
                Align.Center);
        }
    }

    static void Ring(
        Ui ui, Vector2 center, float radius, Vector4 inside, Vector4 rim)
    {
        ui.Take(Area.Around(center, radius));
        ui.Dot(center, radius, inside);
        ui.Arc(center, radius, 1.5f, 0, MathF.Tau, rim);
    }
}
