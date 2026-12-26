using System.Numerics;

namespace Kosmos.Interface;

/// <summary>
/// Panele mapy: z lewej drzewo ciał, z prawej karta wybranego ciała albo
/// orbity statku.
/// </summary>
sealed class MapPanels(Ui ui, MapScreen map)
{
    const float Margin = 30, Top = 58, Bottom = 150;
    const float TreeWidth = 196, CardWidth = 232;
    const float RowHeight = 23, LineHeight = 19, TextSize = 8.5f;
    const double Gravitation = 6.6743e-11;      // m³/(kg·s²)
    const double EarthGravity = 9.80665;        // m/s²
    const double SmallBody = 600e3;             // m, mniejsze są w grupie

    bool showSmall;

    // Wiersz drzewa: ciało albo nagłówek grupy małych ciał.
    readonly record struct Row(int Body, int Depth, bool Group = false);

    /// <summary>Orbita ciała wokół nadrzędnego; gwiazda jej nie ma.
    /// </summary>
    public static Orbit? OrbitOf(StarSystem system, int body)
    {
        int parent = system.Parent[body];
        NBody now = system.State;
        return parent < 0 ? null : Orbit.From(
            now.Positions[body] - now.Positions[parent],
            now.Velocities[body] - now.Velocities[parent],
            now.Mu[parent] + now.Mu[body]);
    }

    /// <summary>Kolor linii i kropki ciała, rozjaśniony dla mapy.</summary>
    public static Vector4 TintOf(Body body)
    {
        Vector3 color = body switch
        {
            { Light: { } light }           => light.Linear,
            { Ground: GroundKind.Living }  => new(0.10f, 0.34f, 1),
            { Color: { } own }             => own.Linear,
            { Look: { } look }             => look.DeepWater.Linear,
            _                              => new(0.5f, 0.55f, 0.6f),
        };
        color /= Math.Max(Math.Max(color.X, color.Y), color.Z);
        // Skały są prawie szare, więc odcień trzeba podbić, żeby go widać.
        var vivid = new Vector3(
            MathF.Pow(color.X, 3), MathF.Pow(color.Y, 3),
            MathF.Pow(color.Z, 3));
        return new(Vector3.Lerp(vivid, Vector3.One, 0.08f), 1);
    }

    /// <summary>Rysuje panele.</summary>
    /// <param name="flight">Lot; cel wybiera się w jego torze.</param>
    /// <param name="state">Stan do narysowania.</param>
    /// <param name="focus">Ciało na środku albo MapScreen.Ship.</param>
    /// <returns>Ciało, które ma być na środku.</returns>
    public int Draw(in Flight flight, InterpolatedState state, int focus)
    {
        int chosen = DrawTree(flight, state, focus);
        DrawCard(flight, focus);
        return chosen;
    }

    int DrawTree(in Flight flight, InterpolatedState state, int focus)
    {
        StarSystem system = flight.World.System;
        Row[] rows = [.. RowsOf(system, focus)];
        float content = (rows.Length + 1) * RowHeight;
        var panel = new Area(
            Margin, Top, TreeWidth,
            Math.Min(content + 12, ui.Height - Top - Bottom));
        Back(panel);
        int chosen = focus;
        Vector3D ship = state.Positions[flight.Craft.Slot];
        int? target = flight.Path.Target;
        Area inside = panel.Inset(6);
        ui.Scroll("drzewo mapy", inside, content, null, y =>
        {
            Area At(int row) => new(
                inside.X, y + row * RowHeight, inside.Width - 6,
                RowHeight - 1);
            if (ui.Button(
                At(0), "Statek", Tone.List, focus == MapScreen.Ship, "",
                TextSize)) chosen = MapScreen.Ship;
            for (int i = 0; i < rows.Length; i++)
                if (DrawRow(system, rows[i], At(i + 1), focus, target,
                    (state.Positions[rows[i].Body] - ship).Length))
                    chosen = rows[i].Body;
        });
        return chosen;
    }

    // Gwiazda, planety, a pod wybraną planetą jej księżyce.
    IEnumerable<Row> RowsOf(StarSystem system, int focus)
    {
        int star = Array.FindIndex(system.Parent, parent => parent < 0);
        yield return new(star, 0);
        int[] around = [.. ChildrenOf(system, star)];
        foreach (int planet in around.Where(b => !Small(system, b)))
        {
            yield return new(planet, 0);
            if (planet != focus
                && (focus < 0 || system.Parent[focus] != planet)) continue;
            foreach (int moon in ChildrenOf(system, planet))
                yield return new(moon, 1);
        }
        int[] small = [.. around.Where(b => Small(system, b))];
        if (small.Length == 0) yield break;
        yield return new(star, 0, Group: true);
        if (!showSmall && !small.Contains(focus)) yield break;
        foreach (int body in small) yield return new(body, 1);
    }

    static bool Small(StarSystem system, int body) =>
        system.Bodies[body].Radius < SmallBody;

    static IEnumerable<int> ChildrenOf(StarSystem system, int parent) =>
        Enumerable.Range(0, system.Bodies.Length)
            .Where(body => system.Parent[body] == parent)
            .OrderBy(body => system.Bodies[body].Orbit!.Distance);

    // Zwraca true, gdy wybrano to ciało.
    bool DrawRow(
        StarSystem system, Row row, Area area, int focus, int? target,
        double away)
    {
        if (row.Group)
        {
            if (ui.Button(
                area, "Małe ciała", Tone.List, false,
                showSmall ? "ukryj" : "pokaż", TextSize))
                showSmall = !showSmall;
            return false;
        }
        bool clicked = ui.Plate(
            area, Tone.List, row.Body == focus, out Vector4 ink);
        Body body = system.Bodies[row.Body];
        float x = area.X + 12 + 12 * row.Depth, y = area.Center.Y;
        ui.Dot(new(x, y), row.Depth == 0 ? 3 : 2.2f, TintOf(body));
        ui.Text(body.Name, x + 10, y - TextSize / 2, TextSize, ink);
        ui.Text(
            row.Body == target ? "cel" : Readout.Distance(away),
            area.Right - 8, y - 3.5f, 7, ink with { W = 0.45f },
            Align.Right);
        return clicked;
    }

    void Back(Area panel)
    {
        ui.Take(panel);
        ui.Box(panel, Palette.Shade with { W = 0.72f }, 10);
    }

    void DrawCard(in Flight flight, int focus)
    {
        bool ship = focus == MapScreen.Ship;
        (string Label, string Value)[] lines =
        [
            .. ship
                ? DescribeShip(flight.Craft)
                : DescribeBody(flight.World.System, focus),
        ];
        const float head = 54, button = 28;
        float height = head + lines.Length * LineHeight
            + (ship ? 0 : button + 8) + button + 16;
        var panel = new Area(
            ui.Width - Margin - CardWidth, Top, CardWidth, height);
        Back(panel);
        float x = panel.X + 16, right = panel.Right - 16;
        (string title, string kind) = ship
            ? (flight.Craft.Rocket.Name, "Statek")
            : (flight.World.System.Bodies[focus].Name,
                KindOf(flight.World.System, focus));
        ui.Text(title, x, panel.Y + 16, 12, Palette.Light);
        ui.Text(kind, x, panel.Y + 35, 7.5f, Palette.Muted);
        float y = panel.Y + head;
        foreach (var (label, value) in lines)
        {
            ui.Text(label, x, y, 8, Palette.Muted);
            ui.Text(value, right, y, 8, Palette.Light, Align.Right);
            y += LineHeight;
        }
        y += 6;
        if (!ship)
        {
            bool chosen = flight.Path.Target == focus;
            if (ui.Button(
                new(x, y, right - x, button),
                chosen ? "To jest cel" : "Ustaw jako cel", Tone.Toggle,
                chosen, size: TextSize))
                flight.Path.Target = chosen ? null : focus;
            y += button + 8;
        }
        if (ui.Button(
            new(x, y, right - x, button), "Siatka odległości", Tone.Toggle,
            map.Grid, size: TextSize)) map.Grid = !map.Grid;
    }

    static string KindOf(StarSystem system, int number)
    {
        Body body = system.Bodies[number];
        int parent = system.Parent[number];
        if (parent < 0) return "Gwiazda";
        if (system.Parent[parent] >= 0)
            return $"Księżyc: {system.Bodies[parent].Name}";
        if (body.Gas != null) return "Planeta gazowa";
        if (body.Radius > 2000e3) return "Planeta";
        if (body.Radius > 400e3) return "Planeta karłowata";
        return body.Orbit!.Eccentricity > 0.5 ? "Kometa" : "Planetoida";
    }

    static IEnumerable<(string, string)> DescribeBody(
        StarSystem system, int number)
    {
        Body body = system.Bodies[number];
        yield return ("Promień", Readout.Distance(body.Radius));
        yield return ("Masa", Scientific(body.Mu / Gravitation, "kg"));
        yield return (
            "Grawitacja",
            body.SurfaceGravity < 0.1
                ? $"{body.SurfaceGravity * 1000:G3} mm/s²"
                : $"{body.SurfaceGravity:G3} m/s², "
                    + $"{body.SurfaceGravity / EarthGravity:G2} g");
        yield return (
            "Prędkość ucieczki",
            Readout.Speed(Math.Sqrt(2 * body.Mu / body.Radius)));
        if (body.AirAt(0).Pressure is > 0 and var pressure)
            yield return ("Ciśnienie", $"{pressure / 1000:G3} kPa");
        if (body.Spin is { } spin)
        {
            yield return ("Obrót", LongTime(Math.Abs(spin.Day))
                + (spin.Day < 0 ? ", wsteczny" : ""));
            yield return ("Nachylenie osi", $"{AxisTilt(system, number):F1}°");
        }
        if (OrbitOf(system, number) is not { Closed: true } orbit)
            yield break;
        yield return ("Obieg", LongTime(orbit.Period));
        yield return ("Półoś orbity", Readout.Distance(orbit.SemiMajor));
        yield return ("Mimośród", $"{orbit.Eccentricity:F3}");
        yield return (
            "Nachylenie orbity",
            $"{TiltOf(orbit, -BodyAxes.Fixed.South):F1}°");
    }

    static IEnumerable<(string, string)> DescribeShip(Craft craft)
    {
        Orbit orbit = craft.Orbit;
        double radius = craft.Body.Radius;
        yield return ("Przy", craft.Body.Name);
        yield return ("Wysokość", Readout.Distance(craft.Altitude));
        if (!craft.Flying) yield break;
        if (orbit.Closed)
        {
            yield return (
                "Apocentrum", Readout.Distance(orbit.Apoapsis - radius));
            yield return ("Obieg", LongTime(orbit.Period));
        }
        yield return (
            "Perycentrum", Readout.Distance(orbit.Periapsis - radius));
        yield return ("Mimośród", $"{orbit.Eccentricity:F3}");
        yield return (
            "Nachylenie", $"{TiltOf(orbit, craft.Body.NorthPole):F1}°");
        yield return ("Zostało", Readout.Speed(craft.DeltaV));
    }

    // Jak w tabelach NASA: od osi orbity do osi obrotu, a obrót wsteczny
    // to ponad 90 stopni.
    static double AxisTilt(StarSystem system, int number)
    {
        Body body = system.Bodies[number];
        double tilt = OrbitOf(system, number) is { Closed: true } orbit
            ? TiltOf(orbit, body.NorthPole) : body.Spin!.Tilt;
        return body.Spin!.Day < 0 ? 180 - tilt : tilt;
    }

    // Kąt między osią orbity a podanym biegunem, stopnie.
    static double TiltOf(Orbit orbit, Vector3D pole) =>
        double.RadiansToDegrees(Math.Acos(Math.Clamp(
            Vector3D.Dot(
                Vector3D.Cross(orbit.MajorAxis, orbit.MinorAxis).Unit,
                pole) * Math.Sign(orbit.SemiMajor),
            -1, 1)));

    static string Scientific(double value, string unit)
    {
        int power = (int)Math.Floor(Math.Log10(value));
        return $"{value / Math.Pow(10, power):F2}·10^{power} {unit}";
    }

    static string LongTime(double seconds) => seconds switch
    {
        < 2 * 86400d        => $"{seconds / 3600:F2} h",
        < 1000 * 86400d     => $"{seconds / 86400:F1} d",
        _                   => $"{seconds / (365.25 * 86400):F1} lat",
    };
}
