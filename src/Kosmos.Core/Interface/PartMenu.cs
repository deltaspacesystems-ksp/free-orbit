using System.Numerics;

namespace Kosmos.Interface;

/// <summary>
/// Część pod wskaźnikiem dostaje obrys i nazwę, a po kliknięciu prawym
/// przyciskiem menu z jej danymi i przełącznikiem.
/// </summary>
/// <param name="ui">Interfejs, na którym rysuje.</param>
/// <param name="toggle">Przełącza część, na przykład rozkłada.</param>
sealed class PartMenu(Ui ui, Action<PlacedPart> toggle)
{
    const float Width = 236, Margin = 14, Row = 17;
    const float SmallText = 7.5f, NameText = 9.5f;

    // Światło Słońca w odległości Ziemi, 1 j.a. w metrach.
    const double SunDistance = 1.495978707e11;

    PlacedPart? hovered, chosen;
    Vector2 corner;

    /// <summary>Zamyka menu, bo statek jest już inny.</summary>
    public void Close() => (hovered, chosen) = (null, null);

    /// <summary>Sprawdza, co jest pod wskaźnikiem.</summary>
    /// <param name="craft">Statek gracza.</param>
    /// <param name="state">Stan, w którym jest rysowany.</param>
    /// <param name="view">Kamera.</param>
    /// <param name="models">Modele części.</param>
    /// <returns>Część do obrysowania; brak = żadna.</returns>
    public PlacedPart? Watch(
        Craft craft, InterpolatedState state, in View view,
        SceneModels models)
    {
        Vector2 hand = ui.Hand;
        // Ciągnięcie kamery nie wybiera części, przez które przejeżdża.
        hovered = ui.OwnsWheel || ui.Pull != null
                || hand.X < 0 || hand.Y < 0
            ? null
            : models.PartAt(craft, state, view.Position, RayAt(view, hand));
        if (ui.Asked) (chosen, corner) = (hovered, hand);
        else if (ui.PressedOutside) chosen = null;
        if (chosen is { } part && !craft.Rocket.Placed.Contains(part))
            chosen = craft.Rocket.Placed
                .FirstOrDefault(other => other.Number == part.Number);
        return chosen ?? hovered;
    }

    Vector3D RayAt(in View view, Vector2 hand) =>
        (view.Forward
            + view.Right * ((2 * hand.X / ui.Width - 1) * view.TanX)
            + view.Up * ((1 - 2 * hand.Y / ui.Height) * view.TanY)).Unit;

    /// <summary>Rysuje nazwę albo menu.</summary>
    public void Draw(World world, Craft craft)
    {
        if (chosen is { } part)
            DrawMenu(world, craft, part);
        else if (hovered is { } under)
            ui.Text(
                under.Type.Name, ui.Hand.X + 16, ui.Hand.Y + 14, 8.5f,
                Palette.Light, shadow: 0.8f);
    }

    void DrawMenu(World world, Craft craft, PlacedPart part)
    {
        string[] about = [.. Wrap(part.Type.About, Width - 2 * Margin)];
        (string, string)[] rows = [.. Describe(world, craft, part)];
        bool opens = part.Type.OpenModel != null;
        float height = 2 * Margin + 20 + 12 * about.Length + 8
            + Row * rows.Length + (opens ? 38 : 0);
        var area = new Area(
            Math.Clamp(corner.X + 14, 8, ui.Width - Width - 8),
            Math.Clamp(corner.Y - 20, 8, ui.Height - height - 8),
            Width, height);
        ui.Take(area);
        ui.Box(area, Palette.Shade with { W = 0.94f }, 8);
        float left = area.X + Margin, y = area.Y + Margin;
        ui.Text(part.Type.Name, left, y, NameText, Palette.Light);
        y += 20;
        foreach (string line in about)
        {
            ui.Text(
                line, left, y, SmallText,
                Palette.Light with { W = 0.55f });
            y += 12;
        }
        y += 8;
        foreach (var (label, value) in rows)
        {
            ui.Text(label, left, y, SmallText, Palette.Muted);
            ui.Text(
                value, area.Right - Margin, y, 8, Palette.Light,
                Align.Right);
            y += Row;
        }
        if (!opens) return;
        bool open = craft.IsOn(part);
        var button = new Area(left, y + 8, Width - 2 * Margin, 26);
        if (ui.Button(button, open ? "Złóż" : "Rozłóż", Tone.Toggle, open))
            toggle(part);
    }

    IEnumerable<string> Wrap(string text, float width)
    {
        string line = "";
        foreach (string word in text.Split(' '))
        {
            string longer = line.Length == 0 ? word : $"{line} {word}";
            if (line.Length > 0 && ui.Measure(longer, SmallText) > width)
            {
                yield return line;
                line = word;
            }
            else
                line = longer;
        }
        if (line.Length > 0) yield return line;
    }

    static IEnumerable<(string Label, string Value)> Describe(
        World world, Craft craft, PlacedPart part)
    {
        PartType type = part.Type;
        double fuel = FuelIn(craft, part);
        yield return ("Masa", $"{(type.Mass + fuel) / 1000:F2} t");
        if (type.Fuel > 0)
            yield return (
                "Paliwo",
                $"{fuel / 1000:F1} z {type.Fuel / 1000:F1} t");
        if (type.Thrust > 0)
        {
            yield return ("Ciąg", $"{type.Thrust / 1000:N0} kN");
            yield return ("Impuls właściwy", $"{type.Isp:F0} s");
        }
        if (type.Charge > 0)
            yield return ("Akumulator", $"{type.Charge / 3600:F1} kWh");
        if (type.Kind == PartKind.Solar)
            yield return (
                "Moc teraz", $"{SolarPower(world, craft, part):N0} W");
        else if (type.Power != 0)
            yield return (
                type.Power > 0 ? "Daje" : "Pobiera",
                $"{Math.Abs(type.Power):N0} W");
        if (type.WingArea > 0)
            yield return ("Pole", $"{type.WingArea:F1} m²");
        if (type.OpenDrag > 0)
            yield return ("Pole czaszy", $"{type.OpenDrag:F0} m²");
        yield return ("Wytrzymuje", $"{type.HeatLimit:F0} K");
        yield return (
            "Odpada",
            craft.Rocket.Next == null || part.Stage == 0
                ? "nigdy"
                : $"z członem {part.Stage}");
    }

    // Paliwo ubywa ze wszystkich zbiorników pracującego członu po równo.
    static double FuelIn(Craft craft, PlacedPart part)
    {
        if (part.Type.Fuel == 0) return 0;
        bool working = part.Stage <= craft.Dropped + 1;
        return !working || craft.Rocket.FuelMass == 0
            ? part.Type.Fuel
            : part.Type.Fuel * craft.Fuel / craft.Rocket.FuelMass;
    }

    // Panel, który się obraca, jest zawsze ustawiony do słońca.
    static double SolarPower(World world, Craft craft, PlacedPart part)
    {
        if (part.Type.OpenModel != null && !craft.IsOn(part)) return 0;
        double sum = 0;
        Body[] bodies = world.System.Bodies;
        for (int i = 0; i < bodies.Length; i++)
        {
            if (bodies[i].Light == null) continue;
            Vector3D away = world.System.State.Positions[craft.Slot]
                - world.System.State.Positions[i];
            double near = SunDistance / away.Length;
            sum += part.Type.Power * near * near;
        }
        return sum;
    }
}
