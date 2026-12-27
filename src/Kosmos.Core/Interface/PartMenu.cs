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

    Vector3D RayAt(in View view, Vector2 hand)
    {
        Vector2 part = ui.ToScreen(hand);
        return (view.Forward
            + view.Right * ((2 * part.X - 1) * view.TanX)
            + view.Up * ((1 - 2 * part.Y) * view.TanY)).Unit;
    }

    /// <summary>Rysuje nazwę albo menu.</summary>
    public void Draw(Craft craft)
    {
        if (chosen is { } part)
            DrawMenu(craft, part);
        else if (hovered is { } under)
            ui.Text(
                under.Type.Name, ui.Hand.X + 16, ui.Hand.Y + 14, 8.5f,
                Palette.Light, shadow: 0.8f);
    }

    void DrawMenu(Craft craft, PlacedPart part)
    {
        string[] about = [.. Wrap(part.Type.About, Width - 2 * Margin)];
        (string, string)[] rows = [.. Describe(craft, part)];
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
        if (ui.Button(button, open ? "Retract" : "Deploy", Tone.Toggle, open))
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
        Craft craft, PlacedPart part)
    {
        PartType type = part.Type;
        double fuel = FuelIn(craft, part);
        yield return ("Mass", $"{(type.Mass + fuel) / 1000:F2} t");
        if (type.Fuel > 0)
            yield return (
                "Fuel",
                $"{fuel / 1000:F1} of {type.Fuel / 1000:F1} t");
        if (type.Thrust > 0)
        {
            yield return (
                "Thrust", type.Thrust < 10
                    ? $"{type.Thrust:F3} N"
                    : $"{type.Thrust / 1000:N0} kN");
            yield return ("Specific impulse", $"{type.Isp:F0} s");
        }
        if (type.Charge > 0)
            yield return (
                "Battery",
                $"{type.Charge / 3600 * craft.ChargeShare:F1} "
                    + $"of {type.Charge / 3600:F1} kWh");
        if (type.Power != 0)
        {
            double power = craft.PowerOf(part), volts = craft.Grid.Volts;
            yield return (
                type.Power > 0 ? "Supplying" : "Drawing",
                $"{Math.Abs(power):N0} W of {Math.Abs(type.Power):N0} W");
            if (volts > 0)
                yield return (
                    "Power", $"{Math.Abs(power) / volts:F1} A "
                        + $"at {volts:F1} V");
        }
        if (type.WingArea > 0)
            yield return ("Area", $"{type.WingArea:F1} m²");
        if (type.WheelTorque > 0)
            yield return ("Torque", $"{type.WheelTorque:F0} N·m");
        if (type.Jet > 0)
            yield return (
                "Hydrazine", $"{craft.Monopropellant:F1} "
                    + $"of {craft.Rocket.Monopropellant:F0} kg on board");
        if (type.OpenDrag > 0)
            yield return ("Canopy area", $"{type.OpenDrag:F0} m²");
        yield return ("Survives", $"{type.HeatLimit:F0} K");
        yield return (
            "Separates",
            craft.Rocket.Next == null || part.Stage == 0
                ? "never"
                : $"with stage {part.Stage}");
    }

    // Każdego rodzaju paliwa ubywa w pracującym członie po równo.
    static double FuelIn(Craft craft, PlacedPart part)
    {
        if (part.Type.Fuel == 0) return 0;
        bool working = part.Fire <= craft.Dropped + 1;
        if (!working) return part.Type.Fuel;
        var (full, left) = part.Type.Solid
            ? (craft.Rocket.Solid.Fuel, craft.Solid)
            : (craft.Rocket.Liquid.Fuel, craft.Fuel - craft.Solid);
        return full > 0 ? part.Type.Fuel * left / full : part.Type.Fuel;
    }
}
