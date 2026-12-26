using System.Numerics;
using Kosmos.Network;
using Kosmos.Rendering;
using static Kosmos.Vector3D;

namespace Kosmos.Interface;

/// <summary>
/// Mapa układu: orbity, siatka odległości, przewidywany tor statku i podpisy.
/// Kliknięcie nazwy ustawia ciało na środku.
/// </summary>
sealed class MapScreen(Renderer renderer, Ui ui, AsteroidBelt? belt)
{
    /// <summary>Numer zamiast ciała, gdy na środku jest statek.</summary>
    public const int Ship = -1;

    const int OrbitSegments = 256, RingSegments = 96, MaxLine = 3072;
    const float OrbitWidth = 1.4f, PathWidth = 2.6f;    // jednostki Ui
    const float LabelSize = 8.5f, IconSize = 13, DotRadius = 2.5f;
    const float Shadow = 0.6f;

    // Bliżej statek widać i bez znaczka, m.
    const double ShipIconFrom = 3000;

    // Mniejsze ciała wokół gwiazdy są w tle, dopóki się ich nie wybierze, m.
    const double SmallBody = 450e3, Planet = 2000e3;

    static readonly Vector4 GridColor = new(0.45f, 0.62f, 0.85f, 1);
    static readonly Vector4 TargetColor = new(0.95f, 0.55f, 0.08f, 1);

    static readonly Vector4 BeltColor = new(0.62f, 0.52f, 0.40f, 1);

    // Kolory kolejnych odcinków toru.
    static readonly Vector4[] LegColors =
    [
        new(0.10f, 0.72f, 1, 1), new(1, 0.42f, 0.05f, 1),
        new(0.75f, 0.25f, 1, 1), new(0.45f, 0.95f, 0.15f, 1),
    ];

    readonly Vector4[] line = new Vector4[MaxLine];
    readonly List<Area> labels = [];        // zajęte już przez podpisy

    /// <summary>Czy pod orbitami widać siatkę odległości.</summary>
    public bool Grid { get; set; } = true;

    /// <summary>Rysuje mapę.</summary>
    /// <param name="flight">Lot.</param>
    /// <param name="state">Stan do narysowania.</param>
    /// <param name="view">Widok kamery.</param>
    /// <param name="focus">Numer ciała na środku albo Ship.</param>
    /// <param name="distance">Odległość kamery od środka, m.</param>
    /// <returns>Numer ciała, które ma być na środku.</returns>
    public int Draw(
        in Flight flight,
        InterpolatedState state,
        in View view,
        int focus,
        double distance)
    {
        StarSystem system = flight.World.System;
        labels.Clear();
        int center = focus == Ship ? flight.Craft.Reference : focus;
        if (Grid) DrawGrid(system, center, state, view, distance);
        DrawBelt(system, state, view, distance);
        int[] order = [.. ByImportance(flight, center)];
        foreach (int body in order)
            if (!Small(system, body) || body == center
                || body == flight.Path.Target)
                DrawOrbit(system, body, center, state, view);
        if (flight.Craft.Flying && flight.Path.Points.Count > 1)
            DrawPath(flight, state, view);

        int chosen = focus;
        foreach (int body in order)
            if (DrawName(flight, body, center, state, view)) chosen = body;
        DrawShip(system, state, view);
        return chosen;
    }

    // Najpierw to, czego podpis nie może zniknąć pod innymi.
    static IEnumerable<int> ByImportance(Flight flight, int center)
    {
        StarSystem system = flight.World.System;
        return Enumerable.Range(0, system.Bodies.Length).OrderByDescending(
            body => body == center ? 4
                : body == flight.Path.Target ? 3
                : body == flight.Craft.Reference ? 2
                : 0)
            .ThenByDescending(body => system.Parent[body] == center)
            .ThenByDescending(body => system.Bodies[body].Radius);
    }

    // Kręgi co okrągłą odległość wokół środka i promienie co 30 stopni.
    void DrawGrid(
        StarSystem system, int body, InterpolatedState state, in View view,
        double distance)
    {
        double decade = Math.Pow(10, Math.Floor(Math.Log10(distance)));
        Vector3D center = state.Positions[body] - view.Position;
        BodyAxes axes = BodyAxes.Fixed;
        foreach (double step in (double[])[0.2, 0.5, 1, 2, 5, 10])
        {
            double radius = decade * step;
            // Kręgi pojawiają się i znikają płynnie razem z oddalaniem.
            double seen = radius / distance;
            float alpha = (float)(Math.Clamp(seen * 8 - 0.8, 0, 1)
                * Math.Clamp(3.2 - seen * 1.1, 0, 1)) * 0.16f;
            if (alpha < 0.005f || radius < system.Bodies[body].Radius * 1.05)
                continue;
            DrawRing(center, radius, alpha, view);
            MarkFaint(
                Readout.Distance(radius),
                center + axes.East * radius, alpha * 3, view);
        }
        for (int spoke = 0; spoke < 12; spoke++)
        {
            (double sin, double cos) = Math.SinCos(Math.Tau * spoke / 12);
            Vector3D way = axes.East * cos + axes.Meridian * sin;
            for (int i = 0; i <= 16; i++)
                line[i] = new(
                    (center + way * (distance * (0.3 + 0.17 * i)))
                        .ToSingle(),
                    0.07f * (1 - i / 16f));
            Stroke(17, GridColor, 1);
        }
    }

    // Tysiące kropek, więc najprostszy kształt i bez podpisów.
    void DrawBelt(
        StarSystem system, InterpolatedState state, in View view,
        double distance)
    {
        // Z bliska kropki tylko by śmieciły między księżycami.
        float seen = (float)Math.Clamp(distance / 5e10 - 0.5, 0, 1);
        if (belt == null || seen == 0) return;
        int star = Array.IndexOf(system.Parent, -1);
        Vector3D center = state.Positions[star] - view.Position;
        for (int i = 0; i < belt.Count; i++)
        {
            Vector3D place = center
                + belt.PlaceAt(i, state.Time, system.State.Mu[star]);
            if (view.Project(place) is not { } at) continue;
            float bright = belt.BrightnessOf(i);
            float side = 0.7f + 0.9f * bright;
            ui.Box(
                new(at.X * ui.Width - side / 2, at.Y * ui.Height - side / 2,
                    side, side),
                BeltColor with { W = seen * (0.2f + 0.6f * bright) });
        }
    }

    void DrawRing(
        Vector3D center, double radius, float alpha, in View view)
    {
        BodyAxes axes = BodyAxes.Fixed;
        for (int i = 0; i <= RingSegments; i++)
        {
            (double sin, double cos) =
                Math.SinCos(Math.Tau * i / RingSegments);
            Vector3D point = center
                + (axes.East * cos + axes.Meridian * sin) * radius;
            line[i] = new(point.ToSingle(), alpha);
        }
        Stroke(RingSegments + 1, GridColor, 1);
    }

    void Stroke(int count, Vector4 color, float width) =>
        renderer.Line(line.AsSpan(0, count), color, width * ui.Scale);

    void MarkFaint(
        string label, Vector3D relative, float alpha, in View view) =>
        Mark(
            label, relative, GridColor with { W = Math.Min(alpha, 0.5f) },
            view, 7, 5);

    /// <summary>
    /// Znaczek statku, gdy jest za daleko, żeby go zobaczyć.
    /// </summary>
    public void DrawShip(
        StarSystem system, InterpolatedState state, in View view)
    {
        if (view.FromRocket.Length < ShipIconFrom) return;
        Vector3D ship = -view.FromRocket;
        Vector4 color = Hidden(system, state, view, ship)
            ? Palette.Muted
            : Palette.Light;
        Mark(
            $"{Icons.Ship}", ship, color, view, IconSize,
            -IconSize / 2);
    }

    /// <summary>Podpisy statków innych graczy: imię i odległość.</summary>
    public void DrawOthers(
        in Flight flight, InterpolatedState state, in View view)
    {
        foreach (Player player in flight.Players)
        {
            if (player.CraftId == flight.Craft.Id
                || flight.World.Find(player.CraftId) is not { } craft)
                continue;
            // Podpis nad nosem, a z daleka przy znaczku.
            Vector3D position = state.Positions[craft.Slot];
            Vector3D shown = position - view.Position;
            bool near = shown.Length < ShipIconFrom;
            if (near)
                shown += position == default ? default : (position
                    - state.Positions[craft.Reference]).Unit
                    * (1.15 * craft.Rocket.Look.Length);
            Vector4 color =
                Hidden(flight.World.System, state, view, shown)
                    ? Palette.Muted
                    : Palette.Light;
            double apart =
                (position - state.Positions[flight.Craft.Slot]).Length;
            if (!near)
                Mark(
                    $"{Icons.Ship}", shown, color, view, IconSize,
                    -IconSize / 2);
            Mark(
                $"{player.Name}  {Readout.Distance(apart)}", shown, color,
                view, LabelSize, near ? -LabelSize : IconSize / 2 + 6);
        }
    }

    // Orbita księżyca obcej planety jest tylko kropką, więc jej nie ma.
    static bool Nearby(StarSystem system, int body, int center)
    {
        int parent = system.Parent[body];
        return parent >= 0
            && (system.Parent[parent] < 0 || parent == center
                || parent == system.Parent[center]);
    }

    static bool Small(StarSystem system, int body) =>
        system.Parent[body] is var parent and >= 0
            && system.Parent[parent] < 0
            && system.Bodies[body].Radius < SmallBody;

    void DrawOrbit(
        StarSystem system, int body, int focus, InterpolatedState state,
        in View view)
    {
        if (!Nearby(system, body, focus)) return;
        if (MapPanels.OrbitOf(system, body) is not { Closed: true } orbit)
            return;

        // Od bieżącego położenia ciała, żeby linia trafiała dokładnie w nie;
        // za ciałem jasna, dalej coraz bledsza.
        Vector3D center =
            state.Positions[system.Parent[body]] - view.Position;
        float strength = body == focus ? 1
            : system.Bodies[body].Radius < Planet ? 0.25f
            : 0.6f;
        for (int i = 0; i <= OrbitSegments; i++)
        {
            float part = (float)i / OrbitSegments;
            // Przy samym ciele punkty są najgęściej, bo tam widać z bliska,
            // że linia jest łamana.
            double turn = Math.Tau * part - Math.Sin(Math.Tau * part);
            Vector3D point = orbit.At(orbit.Anomaly + turn);
            line[i] = new(
                (center + point).ToSingle(),
                strength * (0.12f + 0.88f * part * part));
        }
        Stroke(
            OrbitSegments + 1, MapPanels.TintOf(system.Bodies[body]),
            OrbitWidth);
    }

    void DrawPath(
        in Flight flight, InterpolatedState state, in View view)
    {
        Trajectory path = flight.Path;
        Craft craft = flight.Craft;
        Vector3D center = state.Positions[craft.Reference] - view.Position;
        for (int leg = 0; leg < path.Legs.Count; leg++)
        {
            // Odcinek kończy się tam, gdzie zaczyna następny.
            int first = path.Legs[leg].First;
            int end = leg + 1 < path.Legs.Count
                ? path.Legs[leg + 1].First : path.Points.Count;
            int count = Math.Min(end - first, MaxLine);
            for (int i = 0; i < count; i++)
                line[i] = new(
                    (path.Points[first + i] + center).ToSingle(),
                    1 - 0.6f * i / count);
            Stroke(count, LegColors[leg % LegColors.Length], PathWidth);
        }
        foreach (Trajectory.Mark mark in path.Marks)
            DrawMark(flight, mark, center, view);
        if (path.Nearest is { } meeting) DrawMeeting(meeting, center, view);
    }

    void DrawMark(
        in Flight flight, Trajectory.Mark mark, Vector3D center,
        in View view)
    {
        Trajectory path = flight.Path;
        Vector3D point = path.Points[mark.Point];
        // Podpisy tuż przy statku tylko by się na niego nakładały.
        double apart =
            40 * view.FromRocket.Length * view.TanY / ui.Height;
        if ((point - path.Points[0]).Length < apart) return;
        string body = flight.World.System.Bodies[mark.Body].Name;
        string where = mark.Body == flight.Craft.Reference
            ? "" : $" ({body})";
        string label = mark.Kind switch
        {
            MarkKind.Apoapsis  => $"Apocentrum{where}",
            MarkKind.Periapsis => $"Perycentrum{where}",
            MarkKind.Encounter => $"Okolica: {body}",
            _                  => $"Uderzenie{where}",
        };
        string numbers = mark.Kind is MarkKind.Apoapsis
            or MarkKind.Periapsis
                ? $"{Readout.Distance(mark.Altitude)}, " : "";
        MarkPoint(
            label, $"{numbers}za {Readout.Duration(mark.SecondsAhead)}",
            point + center,
            mark.Kind == MarkKind.Impact ? Palette.Signal : Palette.Light,
            view);
    }

    // Dwa miejsca w tej samej chwili: gdzie będzie statek, a gdzie cel.
    void DrawMeeting(
        Trajectory.Meeting meeting, Vector3D center, in View view)
    {
        Vector3D target = meeting.Target + center;
        line[0] = new(target.ToSingle(), 0.8f);
        line[1] = new((meeting.Ship + center).ToSingle(), 0.8f);
        Stroke(2, TargetColor, 1);
        MarkPoint(
            $"Cel w odległości {Readout.Distance(meeting.Distance)}",
            $"za {Readout.Duration(meeting.SecondsAhead)}", target,
            TargetColor, view);
    }

    // Zwraca true, gdy nazwę kliknięto.
    bool DrawName(
        in Flight flight, int body, int focus, InterpolatedState state,
        in View view)
    {
        StarSystem system = flight.World.System;
        Vector3D position = state.Positions[body];
        Vector3D relative = position - view.Position;
        // Metry na jednostkę ekranu w odległości ciała.
        double unit = relative.Length * 2 * view.TanY / ui.Height;

        // Z daleka księżyc zlewa się z planetą, a wtedy podpis ma planeta.
        int parent = system.Parent[body];
        bool merged = parent >= 0
            && (position - state.Positions[parent]).Length <= 30 * unit;
        if (merged || view.Project(relative) is not { } place) return false;

        bool focused = body == focus, target = body == flight.Path.Target;
        string name = system.Bodies[body].Name;
        double radius = system.Bodies[body].Radius / unit;
        float x = place.X * ui.Width, y = place.Y * ui.Height;
        float top = y + (float)Math.Min(radius, ui.Height) + 9;
        float half = ui.Measure(name, LabelSize) / 2 + 8;
        var area = new Area(x - half, y - 9, 2 * half, top - y + 24);
        var text = new Area(x - half, top - 3, 2 * half, LabelSize + 6);
        bool over = ui.Over(area);
        bool shown = focused || target || over
            || !(Small(system, body) || labels.Exists(text.Meets));

        Vector4 tint = MapPanels.TintOf(system.Bodies[body]);
        if (radius < 3)
            ui.Dot(
                new(x, y), Small(system, body) ? 1.6f : DotRadius,
                tint with { W = over || focused ? 1 : 0.85f });
        if (target)
            ui.Arc(
                new(x, y), (float)Math.Min(radius, ui.Height) + 7, 1.4f, 0,
                MathF.Tau, TargetColor);
        if (shown)
        {
            labels.Add(text);
            ui.Text(
                name, x, top, LabelSize,
                target ? TargetColor
                    : Palette.Light with { W = focused || over ? 1 : 0.6f },
                Align.Center, Shadow);
        }
        return ui.Clicked(area, name);
    }

    void MarkPoint(
        string label, string note, Vector3D relative, Vector4 color,
        in View view)
    {
        if (view.Project(relative) is not { } place) return;
        var at = new Vector2(place.X * ui.Width, place.Y * ui.Height);
        ui.Arc(at, 5, 1.2f, 0, MathF.Tau, color);
        ui.Dot(at, 1.8f, color);
        var text = new Area(at.X + 11, at.Y - 9, ui.Measure(label, 8), 22);
        // Podpis ustępuje miejsca wcześniejszemu.
        while (labels.Exists(text.Meets)) text = text with { Y = text.Y + 25 };
        labels.Add(text);
        ui.Text(label, text.X, text.Y, 8, color, shadow: Shadow);
        ui.Text(
            note, text.X, text.Y + 12, 7.5f, color with { W = 0.65f },
            shadow: Shadow);
    }

    // Napis wyśrodkowany w punkcie podanym względem kamery.
    void Mark(
        string label,
        Vector3D relative,
        Vector4 color,
        in View view,
        float size,
        float below)
    {
        if (view.Project(relative) is not { } place) return;
        ui.Text(
            label, place.X * ui.Width, place.Y * ui.Height + below, size,
            color, Align.Center, Shadow);
    }

    // Czy jakieś ciało zasłania punkt podany względem kamery.
    static bool Hidden(
        StarSystem system,
        InterpolatedState state,
        in View view,
        Vector3D point)
    {
        Vector3D ray = point.Unit;
        for (int body = 0; body < system.Bodies.Length; body++)
        {
            Vector3D center = state.Positions[body] - view.Position;
            double along = Dot(center, ray);
            double aside = (center - ray * along).Length;
            if (along > 0 && along < point.Length
                && aside < system.Bodies[body].Radius) return true;
        }
        return false;
    }
}
