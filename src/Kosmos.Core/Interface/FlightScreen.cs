using System.Numerics;
using Kosmos.Network;
using static Kosmos.Vector3D;

namespace Kosmos.Interface;

/// <summary>
/// Przyrządy w czasie lotu, bez ramek i paneli: liczby leżą na widoku, który
/// ciemnieje ku krawędziom. Na dole kula z prędkością po lewej i wysokością
/// po prawej, dalej orbita i stan rakiety, u góry czas i przełączniki.
/// Liczba, która w tej chwili nic nie znaczy, znika.
/// </summary>
/// <param name="ui">Interfejs, na którym rysuje.</param>
/// <param name="arranger">Stawia przyrządy tam, gdzie chce gracz.</param>
/// <param name="act">Wykonuje polecenie po kliknięciu przycisku.</param>
sealed class FlightScreen(
    Ui ui, Arranger arranger, Action<Command> act)
{
    const float Margin = 26, Column = 92;
    const float SmallText = 7.5f, ValueText = 9.5f, BigText = 19;
    const float BallRadius = 66, DialRadius = 75;

    // Domyślne obszary przyrządów, do przeciągania.
    const float RowWidth = 4 * Column - 20, RowHeight = 62;
    const float BallWidth = 460;

    // Od tego ułamka wytrzymałości cieplnej i od tylu g liczby ostrzegają.
    const double Hot = 0.75, HeavyLoad = 6;

    // Chłodniejsze poszycie, K, nikogo nie obchodzi.
    const double Warm = 400;

    // Podpis, wartość i drobny dopisek pod nią.
    readonly record struct Figure(
        string Label, string Value, string Note = "", bool Alarm = false);

    string StartHint => ui.ByTouch
        ? "The slider on the right fires the engine, the stick steers"
        : "Z fires the engine, W A S D steers";

    readonly NavigationBall ball = new(ui);

    /// <summary>Rysuje przyrządy.</summary>
    /// <returns>Ciąg, 0 do 1, po ewentualnym ruchu dźwigni.</returns>
    public double Draw(in Flight flight, double throttle)
    {
        Craft craft = flight.Craft;
        ui.Shade(
            new(0, ui.Height - 260, ui.Width, 260), Palette.Shade,
            new(1, 1, 0, 1));
        ui.Shade(
            new(0, 0, ui.Width, 96), Palette.Shade with { W = 0.6f },
            new(1, 1, 1, 0));

        DrawSwitches(flight);
        DrawMessage(craft);

        const float edge = 12;
        arranger.Enter(
            "Time", new(Margin - edge, Margin - edge, 212, 34));
        DrawTime(flight);
        DrawModRows(flight, DrawPlayers(flight));

        var row = new Area(
            Margin - edge, ui.Height - Margin - 48, RowWidth, RowHeight);
        arranger.Enter("Orbit", row);
        DrawRow(DescribeOrbit(flight), Margin, Column, Align.Left);

        arranger.Enter(
            "Vessel", row with { X = ui.Width - row.Right });
        DrawRow(
            DescribeState(craft), ui.Width - Margin, -Column, Align.Right);

        arranger.Enter("Navball", new(
            (ui.Width - BallWidth) / 2, BallCenter.Y - DialRadius - 4,
            BallWidth, 2 * DialRadius + 8));
        throttle = DrawBall(flight, throttle);
        arranger.Leave();
        return throttle;
    }

    Vector2 BallCenter =>
        new(ui.Width / 2, ui.Height - Margin - BallRadius + 4);

    void DrawTime(in Flight flight)
    {
        int warp = flight.World.Warp;
        float width = ui.Text(
            flight.MissionTime is { } since
                ? $"T+ {Readout.Duration(since)}"
                : "T− 0:00:00",
            Margin, Margin, 12, Palette.Light);
        var slower = new Area(Margin + width + 12, Margin - 5, 24, 22);
        if (ui.Button(slower, "−", Tone.Toggle)) act(Command.WarpDown);
        if (ui.Button(slower with { X = slower.X + 58 }, "+", Tone.Toggle))
            act(Command.WarpUp);
        ui.Text(
            $"×{warp}", slower.X + 41, slower.Center.Y - 4, 8,
            warp > 1 ? Palette.Signal : Palette.Muted, Align.Center);
    }

    // Kto gra i jakiego tempa czasu chce; obowiązuje najwolniejsze.
    // Zwraca wysokość pierwszego wolnego wiersza.
    float DrawPlayers(in Flight flight)
    {
        float y = Margin + 32;
        if (flight.Players.Count < 2) return y;
        foreach (Player player in flight.Players)
        {
            bool own = player.CraftId == flight.Craft.Id;
            float width = ui.Text(
                player.Name, Margin, y, 8,
                Palette.Light with { W = own ? 1 : 0.7f }, shadow: 0.5f);
            if (player.Warp > 1)
                ui.Text(
                    $"×{player.Warp}", Margin + width + 8, y, 8,
                    Palette.Signal, shadow: 0.5f);
            y += 17;
        }
        return y + 8;
    }

    // To, co mody pokazują przez Ship.Show.
    void DrawModRows(in Flight flight, float y)
    {
        foreach (var (label, value)
            in flight.World.ModScreen.RowsFor(flight.Craft))
        {
            float width = ui.Text(
                label, Margin, y, 8, Palette.Muted, shadow: 0.5f);
            ui.Text(
                value, Margin + width + 8, y, 8, Palette.Light, shadow: 0.5f);
            y += 17;
        }
    }

    void DrawSwitches(in Flight flight)
    {
        const float width = 60;
        var pause = new Area(
            ui.Width - Margin - width + 12, Margin - 6, width, 24);
        Area map = pause with { X = pause.X - width - 4 };
        if (ui.Button(map, "Map", Tone.Toggle, flight.MapOpen))
            act(Command.Map);
        if (ui.Button(pause, "Pause", Tone.Toggle)) act(Command.Pause);
    }

    void DrawMessage(Craft craft)
    {
        if (craft.Crashed) return;
        (string text, Vector4 color) = Overheating(craft)
            ? ("The hull is overheating, turn broadside", Palette.Signal)
            : !craft.Powered
                ? ("No power: controls and engine are dead",
                    Palette.Signal)
            : LowCharge(craft)
                ? (craft.Rocket.HasPanels
                    ? "Power is low, deploy the panels and face the sun"
                    : "Power is low", Palette.Signal)
            : craft.Landed && !craft.Burning
                ? (StartHint, Palette.Light)
                : ("", default);
        ui.Text(
            text, ui.Width / 2, Margin + 1, 9.5f, color, Align.Center,
            shadow: 0.5f);
    }

    static bool Overheating(Craft craft) =>
        craft.SkinTemperature > Hot * craft.Rocket.HeatLimit;

    // Mało w akumulatorach i dalej ubywa.
    internal static bool LowCharge(Craft craft) =>
        craft.Rocket.Battery.Capacity > 0 && craft.ChargeShare < 0.1
            && craft.Grid.Amps > 0;

    // Rząd liczb wzdłuż dolnej krawędzi, od x co step.
    void DrawRow(
        IEnumerable<Figure> figures, float x, float step, Align align)
    {
        float top = ui.Height - Margin - 40;
        foreach (Figure figure in figures)
        {
            ui.Text(
                figure.Label, x, top, SmallText, Palette.Muted, align);
            ui.Text(
                figure.Value, x, top + 15, ValueText,
                figure.Alarm ? Palette.Signal : Palette.Light, align);
            ui.Text(
                figure.Note, x, top + 32, SmallText, Palette.Muted, align);
            x += step;
        }
    }

    static IEnumerable<Figure> DescribeOrbit(Flight flight)
    {
        Craft craft = flight.Craft;
        if (!craft.Flying) yield break;
        Orbit orbit = craft.Orbit;
        double radius = craft.Body.Radius;
        if (orbit.Closed)
            yield return new(
                "Apoapsis", Readout.Distance(orbit.Apoapsis - radius),
                $"in {Readout.Duration(orbit.TimeToApoapsis)}");
        // Perycentrum głęboko pod ziemią to po prostu lot, który spadnie.
        if (orbit.Periapsis > 0.95 * radius)
            yield return new(
                "Periapsis", Readout.Distance(orbit.Periapsis - radius));
        if (flight.Path.Closest is { } passing)
            yield return new(
                flight.World.System.Bodies[passing.Body].Name,
                passing.Altitude > 0
                    ? Readout.Distance(passing.Altitude)
                    : "impact",
                $"in {Readout.Duration(passing.SecondsAhead)}");
    }

    // Od prawej krawędzi do środka.
    static IEnumerable<Figure> DescribeState(Craft craft)
    {
        if (craft.Rocket.FuelMass > 0)
            yield return new(
                "Fuel", $"{FuelLeft(craft) * 100:F0}%",
                $"{craft.DeltaV:F0} m/s", FuelLeft(craft) < 0.1);
        if (craft.Rocket.Battery.Capacity > 0 && craft.Grid is var grid)
            yield return new(
                "Power", $"{craft.ChargeShare * 100:F0}%",
                $"{grid.Volts:F1} V, {-grid.Amps:+0.0;−0.0;0} A",
                !craft.Powered || LowCharge(craft));
        if (craft.Flying)
            yield return new(
                "G-force", $"{craft.Load:F1} g", "",
                craft.Load > HeavyLoad);
        if (craft.SkinTemperature > Warm)
            yield return new(
                "Hull", $"{craft.SkinTemperature:F0} K", "",
                Overheating(craft));
        else if (craft.DynamicPressure > 100)
            yield return new(
                "Drag", $"{craft.DynamicPressure / 1000:F1} kPa",
                $"Mach {craft.Mach:F1}");
    }

    internal static double FuelLeft(Craft craft) => craft.Rocket.FuelMass > 0
        ? craft.Fuel / craft.Rocket.FuelMass
        : 0;

    // Kula z ciągiem po lewej i paliwem po prawej stronie.
    double DrawBall(in Flight flight, double throttle)
    {
        Craft craft = flight.Craft;
        Vector2 center = BallCenter;
        (string course, string pitch) =
            ball.Draw(flight, center, BallRadius);
        throttle = ui.Lever(center, DialRadius, throttle, Palette.Light);
        double fuel = FuelLeft(craft);
        ui.Dial(
            center, DialRadius, 1, fuel,
            fuel < 0.1 ? Palette.Signal : Palette.Light);
        DrawHolds(craft, center);
        DrawSpeed(craft, center, $"hdg {course}   pitch {pitch}");
        DrawHeight(craft, center);
        return throttle;
    }

    void DrawSpeed(Craft craft, Vector2 center, string attitude)
    {
        float right = center.X - DialRadius - 52, top = center.Y - 32;
        ui.Text(
            !craft.NearGround ? "Speed"
                : craft.Body.Gas != null ? "Relative to clouds"
                : "Relative to ground", right, top,
            SmallText, Palette.Muted, Align.Right);
        ui.Text(
            Readout.Speed(craft.Heading.Length), right, top + 15, BigText,
            Palette.Light, Align.Right);
        ui.Text(
            attitude, right, top + 50, SmallText, Palette.Muted,
            Align.Right);
    }

    // Nisko liczy się odległość od gruntu, a na orbicie poziom morza.
    void DrawHeight(Craft craft, Vector2 center)
    {
        float left = center.X + DialRadius + 24, top = center.Y - 32;
        ui.Text(
            craft.Body.Gas != null ? "Above the 1 bar level"
                : craft.NearGround ? "Above ground" : "Above sea level",
            left, top, SmallText, Palette.Muted);
        ui.Text(
            Readout.Distance(
                craft.NearGround && craft.Body.Gas == null
                    ? craft.Height : craft.Altitude),
            left, top + 15, BigText, Palette.Light);
        double climb = Dot(craft.SurfaceVelocity, craft.Position.Unit);
        ui.Text(
            Readout.Change(climb), left, top + 50, SmallText,
            Palette.Muted);
    }

    void DrawHolds(Craft craft, Vector2 center)
    {
        const float size = 24, step = 30;
        var top = new Area(
            center.X - DialRadius - 14 - size, center.Y - step - size / 2,
            size, size);
        Hold(craft, top, Icons.Prograde, "prograde, 1",
            Attitude.Prograde, Command.Prograde);
        Hold(craft, top with { Y = top.Y + step }, Icons.Retrograde,
            "retrograde, 2", Attitude.Retrograde, Command.Retrograde);
        Hold(craft, top with { Y = top.Y + 2 * step }, Icons.Vertical,
            "vertical, 3", Attitude.Vertical, Command.Vertical);
    }

    // Sam znak; jego nazwa i klawisz pokazują się pod wskaźnikiem.
    void Hold(
        Craft craft,
        Area area,
        char icon,
        string hint,
        Attitude attitude,
        Command command)
    {
        bool active = craft.Input.Hold == attitude;
        if (ui.Plate(area, Tone.Toggle, active, out Vector4 ink))
            act(command);
        ui.Text(
            $"{icon}", area.Center.X, area.Center.Y - 6, 12, ink,
            Align.Center);
        if (ui.Over(area))
            ui.Text(
                hint, area.X - 10, area.Center.Y - 4, 8, Palette.Light,
                Align.Right, shadow: 0.8f);
    }
}
