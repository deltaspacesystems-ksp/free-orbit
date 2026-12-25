using System.Numerics;
using Kosmos.Network;
using Kosmos.Rendering;
using static Kosmos.Vector3D;

namespace Kosmos.Interface;

/// <summary>
/// Mapa układu: orbity ciał, przewidywany tor statku i podpisy. Kliknięcie
/// nazwy ustawia ciało na środku.
/// </summary>
sealed class MapScreen(Renderer renderer, Ui ui)
{
    const int OrbitSegments = 256;
    const float OrbitWidth = 1.3f, PathWidth = 2.4f;    // jednostki Ui
    const float LabelSize = 8.5f, IconSize = 13, DotRadius = 2.5f;
    const float Shadow = 0.6f;

    // Bliżej statek widać i bez znaczka, m.
    const double ShipIconFrom = 3000;

    readonly Vector4[] line = new Vector4[2048];

    /// <summary>Rysuje mapę.</summary>
    /// <param name="flight">Lot.</param>
    /// <param name="state">Stan do narysowania.</param>
    /// <param name="view">Widok kamery.</param>
    /// <param name="focus">Numer ciała na środku.</param>
    /// <returns>Numer ciała, które ma być na środku.</returns>
    public int Draw(
        in Flight flight,
        InterpolatedState state,
        in View view,
        int focus)
    {
        StarSystem system = flight.World.System;
        for (int body = 0; body < system.Bodies.Length; body++)
            DrawOrbit(system, body, state, view);
        if (flight.Craft.Flying) DrawPath(flight, state, view);

        int chosen = focus;
        for (int body = 0; body < system.Bodies.Length; body++)
            if (DrawName(system, body, state, view, body == focus))
                chosen = body;
        DrawShip(system, state, view);
        return chosen;
    }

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
            $"{Typeface.Ship}", ship, color, view, IconSize,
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
                    $"{Typeface.Ship}", shown, color, view, IconSize,
                    -IconSize / 2);
            Mark(
                $"{player.Name}  {Readout.Distance(apart)}", shown, color,
                view, LabelSize, near ? -LabelSize : IconSize / 2 + 6);
        }
    }

    void DrawOrbit(
        StarSystem system, int body, InterpolatedState state, in View view)
    {
        int parent = system.Parent[body];
        if (parent < 0) return;
        NBody now = system.State;
        var orbit = Orbit.From(
            now.Positions[body] - now.Positions[parent],
            now.Velocities[body] - now.Velocities[parent],
            now.Mu[parent] + now.Mu[body]);
        if (!orbit.Closed) return;

        // Od bieżącego położenia ciała, żeby linia trafiała dokładnie w nie;
        // dalej coraz bledsza.
        Vector3D center = state.Positions[parent] - view.Position;
        for (int i = 0; i <= OrbitSegments; i++)
        {
            float part = (float)i / OrbitSegments;
            Vector3D point = orbit.At(orbit.Anomaly + Math.Tau * part);
            line[i] = new((center + point).ToSingle(), 0.8f - 0.6f * part);
        }
        renderer.Line(
            line.AsSpan(0, OrbitSegments + 1), Palette.Muted,
            OrbitWidth * ui.Scale);
    }

    void DrawPath(
        in Flight flight, InterpolatedState state, in View view)
    {
        Trajectory path = flight.Path;
        Craft craft = flight.Craft;
        Vector3D center = state.Positions[craft.Reference] - view.Position;
        int count = path.Points.Count;
        for (int i = 0; i < count; i++)
        {
            float fading = 1 - 0.7f * i / count;
            line[i] = new((path.Points[i] + center).ToSingle(), fading);
        }
        renderer.Line(
            line.AsSpan(0, count), Palette.Signal, PathWidth * ui.Scale);

        string HeightAt(int point) => Readout.Distance(
            path.Points[point].Length - craft.Body.Radius);
        // Podpisy tuż przy statku tylko by się na niego nakładały.
        double apart =
            60 * view.FromRocket.Length * view.TanY / ui.Height;
        bool Apart(int point) =>
            (path.Points[point] - craft.Position).Length > apart;
        if (path.Apoapsis >= 0 && Apart(path.Apoapsis))
            MarkPoint(
                $"Apocentrum {HeightAt(path.Apoapsis)}",
                path.Points[path.Apoapsis] + center, Palette.Light, view);
        if (path.Periapsis >= 0 && Apart(path.Periapsis))
            MarkPoint(
                $"Perycentrum {HeightAt(path.Periapsis)}",
                path.Points[path.Periapsis] + center, Palette.Light, view);
        if (path.Hit && Apart(count - 1))
            MarkPoint("Uderzenie", path.Points[^1] + center,
                Palette.Signal, view);
        else if (path.Closest is { } passing)
            MarkPoint(
                $"{flight.World.System.Bodies[passing.Body].Name} "
                    + Readout.Distance(passing.Altitude),
                path.Points[passing.Point] + center, Palette.Light, view);
    }

    // Zwraca true, gdy nazwę kliknięto.
    bool DrawName(
        StarSystem system,
        int body,
        InterpolatedState state,
        in View view,
        bool focused)
    {
        Vector3D position = state.Positions[body];
        Vector3D relative = position - view.Position;
        // Metry na jednostkę ekranu w odległości ciała.
        double unit = relative.Length * 2 * view.TanY / ui.Height;

        // Z daleka księżyc zlewa się z planetą, a wtedy podpis ma planeta.
        int parent = system.Parent[body];
        bool merged = parent >= 0
            && (position - state.Positions[parent]).Length <= 30 * unit;
        if (merged || view.Project(relative) is not { } place) return false;

        string name = system.Bodies[body].Name;
        double radius = system.Bodies[body].Radius / unit;
        Vector4 color = Palette.Light with { W = focused ? 1 : 0.6f };
        float x = place.X * ui.Width, y = place.Y * ui.Height;
        if (radius < 3)
            ui.Dot(new(x, y), DotRadius, color);
        float top = y + (float)Math.Min(radius, ui.Height) + 9;
        ui.Text(
            name, x, top, LabelSize, color, Align.Center, Shadow);
        float half = Ui.Measure(name, LabelSize) / 2 + 8;
        return ui.Clicked(
            new(x - half, y - 9, 2 * half, top - y + LabelSize + 16));
    }

    void MarkPoint(
        string label, Vector3D relative, Vector4 color, in View view)
    {
        if (view.Project(relative) is { } place)
            ui.Dot(
                new(place.X * ui.Width, place.Y * ui.Height), DotRadius,
                color);
        Mark(label, relative, color, view, LabelSize, 9);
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
