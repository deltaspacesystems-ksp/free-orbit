using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using Kosmos.Interface;
using Kosmos.Network;
using Kosmos.Rendering;

namespace Kosmos;

/// <summary>
/// Gra niezależna od platformy: jeden gracz steruje światem przez jego API,
/// a reszta to kamery, interfejs i rysowanie.
/// </summary>
public sealed class Game
{
    // Po przycięciu systemu nie nadrabiamy sekund lotu naraz.
    const float LongestFrame = 0.1f;

    const double ThrottleSpeed = 0.6;       // pełny zakres w 1/0.6 s
    const float MenuDrift = 0.04f;          // rad/s
    const float LossDelay = 1.5f;           // s, najpierw widać wybuch
    const float NoticeTime = 2.5f;          // s

    // Granice przybliżenia: w metrach, w długościach rakiety i w promieniach
    // ciała na środku mapy.
    const float FarthestFlight = 2e6f, FarthestMap = 1e12f;
    const float NearestFlight = 1.15f, NearestMap = 1.15f;

    static readonly int[] Warps =
        [1, 2, World.MaxPreciseWarp, 10, 100, 1000, 10_000, World.MaxWarp];

    enum Screen
    {
        Menu,
        Network,
        Flight,
        Paused,
    }

    readonly Renderer renderer;
    readonly Content content;
    readonly (int Body, int Site)[] launchSites;
    readonly string[] rockets;
    readonly MenuScreen.Choice[] siteChoices, rocketChoices;
    readonly Camera flightCamera = new(yaw: 2.9f, pitch: 0.08f);
    readonly Camera mapCamera = new(yaw: 0.5f, pitch: 0.7f);
    readonly Ui ui;
    readonly MapScreen map;
    readonly FlightScreen instruments;
    readonly MenuScreen menu;
    readonly SmokeTrail smoke = new();
    readonly Fleet fleet = new();

    Session session;
    Guest? joining;         // gra, z którą dopiero się łączymy
    string playerName = "Gracz", address = "";
    string? invitation;     // adres dla innych, gdy to nasza gra w sieci

    World world;
    Craft ship;
    Trajectory path;
    InterpolatedState state;

    Screen screen;
    bool mapOpen;
    int focus;              // numer ciała na środku mapy
    int launchSite, rocket;
    (byte[] World, double? Liftoff)? saved;
    double? liftoff;        // czas świata, brak = jeszcze stoi
    Attitude hold;
    double throttle;
    double untilTick;       // sekundy gry jeszcze nieprzerobione na takty
    float clock, crashAge;
    Forecast forecast = Forecast.Cumulus;
    (string Text, float Left) notice = ("", 0);

    // Kierunki na ekranie w poprzedniej klatce i kamera względem środka
    // najbliższego ciała, w jego obracającym się układzie.
    Vector3D pastRight, pastUp, pastCamera;
    int pastBody;

    /// <summary>
    /// Próbki na promień w chmurach. Rozdzielczość dobiera się sama, a to
    /// jest zapas na najtrudniejsze widoki, ku horyzontowi.
    /// </summary>
    public int CloudSteps { get; init; } = 72;

    /// <summary>Czy gracz wybrał zakończenie gry.</summary>
    public bool Finished { get; private set; }

    /// <summary>Zaczyna od menu, z pierwszą rakietą na platformie.</summary>
    public Game(Renderer renderer, Content content)
    {
        this.renderer = renderer;
        this.content = content;
        ui = new(renderer);
        map = new(renderer, ui);
        instruments = new(ui, Do);
        menu = new(ui, renderer, Do);

        Body[] bodies = new StarSystem(content.Bodies).Bodies;
        launchSites =
        [
            .. bodies.SelectMany((body, i) => body.LaunchSites
                .Select((_, site) => (i, site))),
        ];
        siteChoices =
        [
            .. launchSites.Select(at => Describe(
                bodies[at.Body], bodies[at.Body].LaunchSites[at.Site])),
        ];
        rockets = [.. content.Rockets.Keys];
        rocketChoices = [.. content.Rockets.Values.Select(Describe)];
        renderer.LoadMaps([.. bodies.Select(b => b.Surface).OfType<Surface>()]);
        StartAlone();
    }

    static MenuScreen.Choice Describe(Body body, LaunchSite site) => new(
        site.Name,
        body.Name,
        $"{Math.Abs(site.Latitude):F1}° "
            + (site.Latitude < 0 ? "S" : "N")
            + $", {Math.Abs(site.Longitude):F1}° "
            + (site.Longitude < 0 ? "W" : "E")
            + $", ciążenie {body.SurfaceGravity:F1} m/s²");

    static MenuScreen.Choice Describe(Rocket rocket)
    {
        double full = rocket.DryMass + rocket.FuelMass;
        double speed =
            rocket.ExhaustVelocity * Math.Log(full / rocket.DryMass);
        return new(
            rocket.Name,
            $"{full / 1000:F0} t",
            $"{rocket.Thrust / 1000:F0} kN, zapas "
                + Readout.Speed(speed));
    }

    [MemberNotNull(
        nameof(session), nameof(world), nameof(ship), nameof(path),
        nameof(state))]
    void StartAlone()
    {
        var fresh = new World(content);
        var (body, site) = launchSites[launchSite];
        fresh.WaitForMorning(body, site);
        fresh.Spawn(rockets[rocket], body, site);
        Begin(
            new Host(fresh, forecast, fresh.Time, playerName, Chosen), null);
    }

    Loadout Chosen => new(
        rockets[rocket], launchSites[launchSite].Body,
        launchSites[launchSite].Site);

    [MemberNotNull(
        nameof(session), nameof(world), nameof(ship), nameof(path),
        nameof(state))]
    void Begin(Session begun, double? started)
    {
        session?.Dispose();
        session = begun;
        invitation = null;
        fleet.Clear();
        Enter(started);
        flightCamera.Distance = ship.Rocket.Look.Length * 2.7f;
        mapOpen = false;
    }

    [MemberNotNull(
        nameof(world), nameof(ship), nameof(path), nameof(state))]
    void Enter(double? started)
    {
        world = session.World;
        liftoff = started;
        ship = world.Find(session.ShipId)!;
        path = new(world.System);
        state = new(world);
        hold = ship.Input.Hold;
        throttle = ship.Input.Throttle;
        untilTick = 0;
        crashAge = 0;
        smoke.Clear();
        renderer.ForgetPast();
    }

    // W sieci świat należy do wszystkich, więc od nowa jest tylko rakieta.
    void Restart()
    {
        if (session.Shared) session.Restart();
        else StartAlone();
    }

    void HostGame()
    {
        // Świat z menu ma jeszcze stare imię i stoi od otwarcia menu.
        StartAlone();
        var host = (Host)session;
        try
        {
            host.Listen(Protocol.DefaultPort);
        }
        catch (SocketException)
        {
            Notify($"Port {Protocol.DefaultPort} jest zajęty");
            return;
        }
        invitation = host.Invitation;
        screen = Screen.Flight;
        Notify($"Inni dołączają pod adres {invitation}");
    }

    void Join()
    {
        if (joining != null) return;
        if (string.IsNullOrWhiteSpace(address))
        {
            Notify("Wpisz adres gry");
            return;
        }
        joining = new(content, address, playerName, Chosen);
    }

    void StopJoining()
    {
        joining?.Dispose();
        joining = null;
    }

    void ContinueJoining()
    {
        if (joining is not { } guest) return;
        guest.Poll();
        if (guest.Ended is { } reason)
        {
            StopJoining();
            Notify(reason);
        }
        else if (guest.Ready)
        {
            joining = null;
            Begin(guest, null);
            screen = Screen.Flight;
        }
    }

    /// <summary>Wykonuje jednorazowe polecenie gracza.</summary>
    public void Do(Command command)
    {
        // Litery idą wtedy do pola tekstowego.
        if (ui.Typing && command is not (Command.Confirm or Command.Pause))
            return;
        switch (screen)
        {
            case Screen.Menu:
                DoInMenu(command);
                break;
            case Screen.Network when command == Command.Confirm:
                Join();
                break;
            case Screen.Network when command == Command.Pause:
                StopJoining();
                screen = Screen.Menu;
                break;
            case Screen.Network:
                break;
            case Screen.Paused:
                DoInPause(command);
                break;
            default:
                DoInFlight(command);
                break;
        }
    }

    void DoInMenu(Command command)
    {
        switch (command)
        {
            case Command.Confirm:
                screen = Screen.Flight;
                break;
            case Command.NextRocket:
                rocket = (rocket + 1) % rockets.Length;
                StartAlone();
                break;
            case Command.NextBody:
                launchSite = (launchSite + 1) % launchSites.Length;
                StartAlone();
                break;
        }
    }

    void DoInPause(Command command)
    {
        if (command is not (Command.Pause or Command.Restart
            or Command.QuickSave or Command.QuickLoad)) return;
        if (command != Command.Pause) DoInFlight(command);
        screen = Screen.Flight;
    }

    void DoInFlight(Command command)
    {
        switch (command)
        {
            case Command.FullThrottle:
                throttle = 1;
                break;
            case Command.CutThrottle:
                throttle = 0;
                break;
            case Command.WarpUp:
                session.Wish = Warps.FirstOrDefault(
                    warp => warp > session.Wish, World.MaxWarp);
                break;
            case Command.WarpDown:
                session.Wish =
                    Warps.LastOrDefault(warp => warp < session.Wish, 1);
                break;
            case Command.Prograde:
                ToggleHold(Attitude.Prograde);
                break;
            case Command.Retrograde:
                ToggleHold(Attitude.Retrograde);
                break;
            case Command.Vertical:
                ToggleHold(Attitude.Vertical);
                break;
            case Command.Restart:
            case Command.Confirm when ship.Crashed:
                Restart();
                break;
            case Command.QuickSave:
                saved = (world.Save(), liftoff);
                Notify("Zapisano");
                break;
            case Command.QuickLoad when session.Shared:
                Notify("W sieci nie da się cofnąć czasu");
                break;
            case Command.QuickLoad:
                Load();
                break;
            case Command.Map:
                ToggleMap();
                break;
            case Command.NextFocus when mapOpen:
                Focus((focus + 1) % world.System.Bodies.Length);
                break;
            case Command.Pause:
                screen = Screen.Paused;
                break;
        }
    }

    void ToggleHold(Attitude wanted) =>
        hold = hold == wanted ? Attitude.Free : wanted;

    void Notify(string text) => notice = (text, NoticeTime);

    void Load()
    {
        if (saved is not { } copy)
        {
            Notify("Nie ma zapisu");
            return;
        }
        Begin(
            new Host(
                World.Load(content, copy.World), session.Forecast,
                session.WeatherSince, playerName, Chosen),
            copy.Liftoff);
        Notify("Wczytano");
    }

    void ToggleMap()
    {
        mapOpen = !mapOpen;
        if (mapOpen) Focus(ship.Reference);
        renderer.ForgetPast();
    }

    // Ustawia ciało na środku mapy, tak żeby zmieściła się i orbita statku.
    void Focus(int body)
    {
        focus = body;
        double size = 3.5 * world.System.Bodies[body].Radius;
        Orbit orbit = ship.Orbit;
        if (body == ship.Reference && ship.Flying && orbit.Closed)
            size = Math.Max(size, 2.6 * orbit.Apoapsis);
        mapCamera.Distance = (float)size;
        renderer.ForgetPast();
    }

    void Leave()
    {
        screen = Screen.Menu;
        StartAlone();
    }

    /// <summary>Przesuwa świat i rysuje jedną klatkę.</summary>
    /// <param name="seconds">Czas od poprzedniej klatki.</param>
    /// <param name="controls">Sterowanie w tej klatce.</param>
    /// <param name="width">Szerokość okna, piksele.</param>
    /// <param name="height">Wysokość okna, piksele.</param>
    public void Frame(
        float seconds, in Controls controls, int width, int height)
    {
        seconds = MathF.Min(seconds, LongestFrame);
        notice.Left -= seconds;
        ui.Begin(controls.Pointer, controls.Typed);
        ContinueJoining();
        MoveCamera(seconds, controls);
        if (screen != Screen.Paused || session.Shared)
        {
            clock = (clock + seconds) % 1000;
            Steer(seconds, screen == Screen.Flight ? controls : default);
            AdvanceWorld(seconds);
        }
        if (!renderer.Begin(width, height)) return;
        Render();
        renderer.End();
    }

    bool InMenu => screen is Screen.Menu or Screen.Network;

    void MoveCamera(float seconds, in Controls controls)
    {
        if (screen == Screen.Paused) return;
        if (InMenu) flightCamera.Drift(MenuDrift * seconds);
        Controls moves = ui.OwnsPointer
            ? controls with { DragX = 0, DragY = 0 }
            : controls;
        if (mapOpen)
            mapCamera.Move(
                moves,
                (float)world.System.Bodies[focus].Radius * NearestMap,
                FarthestMap);
        else
            flightCamera.Move(
                moves,
                ship.Rocket.Look.Length * NearestFlight,
                FarthestFlight);
    }

    void Steer(float seconds, in Controls controls)
    {
        double change = controls.Throttle * seconds * ThrottleSpeed;
        throttle = Math.Clamp(throttle + change, 0, 1);
        if (ship.Crashed)
        {
            crashAge += seconds;
            throttle = 0;
        }
        if (controls.Steer != default) hold = Attitude.Free;
        session.Steer(new(controls.Steer, throttle, hold));
    }

    void AdvanceWorld(float seconds)
    {
        session.Poll();
        untilTick += seconds * session.Pace;
        while (untilTick >= World.Tick)
        {
            state.RememberTick();
            if (!session.Step())
            {
                // Następny takt jeszcze nie przyszedł.
                untilTick = World.Tick;
                break;
            }
            untilTick -= World.Tick;
            FollowSession();
        }
        fleet.Update(world, seconds);
        if (session.Ended is { } reason)
        {
            Leave();
            Notify(reason);
        }
        if (ship.Flying) liftoff ??= world.Time;
        // Przy dużym przyspieszeniu prosta między taktami ścinałaby orbitę,
        // więc tam rysujemy ostatni takt.
        bool smooth = world.Warp <= World.MaxPreciseWarp;
        state.Blend(smooth ? (float)(untilTick / World.Tick) : 1);
    }

    // Po takcie gracz może mieć nową rakietę, a gość nawet nowy świat.
    void FollowSession()
    {
        if (session.ShipId != ship.Id)
        {
            Enter(null);
            return;
        }
        if (session.World != world)
        {
            world = session.World;
            path = new(world.System);
        }
        ship = world.Find(session.ShipId)!;
        state.Follow(world);
    }

    void Render()
    {
        float aspect = (float)renderer.Width / renderer.Height;
        View view = mapOpen
            ? mapCamera.LookAt(
                state.Positions[focus], state.Positions[ship.Slot], aspect)
            : flightCamera.LookAt(ship, state, aspect);
        // W menu rakieta stoi na środku tego, co zostaje obok arkusza.
        if (InMenu)
            view = view.Aside(
                -flightCamera.Distance * view.TanX
                    * MenuScreen.SheetWidth / ui.Width);
        SceneData.Effects effects = DescribeEffects(view);
        renderer.Scene(
            SceneData.Describe(world, ship, state, view, effects),
            smoke.Describe(
                view.Position - state.Positions[ship.Reference],
                ship.Body.AxesAt(state.Time)),
            fleet.Describe(world, ship, state, view));
        DrawInterface(view);
        if (notice.Left > 0)
            ui.Text(
                notice.Text, ui.Width / 2, 96, 9.5f, Palette.Light,
                Align.Center, shadow: 0.5f);
        ui.End();
    }

    void DrawInterface(in View view)
    {
        if (screen == Screen.Menu)
        {
            DrawMenu();
            return;
        }
        if (screen == Screen.Network)
        {
            menu.DrawNetwork(
                $"{rocketChoices[rocket].Name}, "
                    + siteChoices[launchSite].Name,
                ref playerName, ref address, joining != null, HostGame);
            return;
        }
        if (ship.Flying) path.Predict(ship);
        double? missionTime = world.Time - liftoff;
        var flight = new Flight(
            world, ship, path, state.RotationOf(ship), missionTime, mapOpen,
            session.Players);
        if (mapOpen)
        {
            int chosen = map.Draw(flight, state, view, focus);
            if (chosen != focus) Focus(chosen);
        }
        else
        {
            map.DrawShip(world.System, state, view);
        }
        map.DrawOthers(flight, state, view);
        if (screen == Screen.Paused)
        {
            menu.DrawPause(
                saved != null && !session.Shared, invitation, session.Shared,
                Leave, () => Finished = true);
        }
        else
        {
            throttle = instruments.Draw(flight, throttle);
            if (ship.Crashed && crashAge > LossDelay)
                menu.DrawLoss(ship.Damage, Leave);
        }
    }

    void DrawMenu()
    {
        var before = (rocket, launchSite, forecast);
        bool network = menu.DrawMain(
            rocketChoices, ref rocket, siteChoices, ref launchSite,
            ref forecast, content.Errors);
        if (before != (rocket, launchSite, forecast)) StartAlone();
        if (network) screen = Screen.Network;
    }

    // Dolicza też to, co pamiętamy między klatkami: widok i smugę.
    SceneData.Effects DescribeEffects(in View view)
    {
        BodyAxes shipAxes = ship.Body.AxesAt(state.Time);
        Vector3D center = state.Positions[ship.Reference];
        Plume plume = Plume.From(ship.Rocket, ship.Body, ship.Altitude);
        smoke.Update(
            ship, state.Positions[ship.Slot] - center, shipAxes, plume.Exit,
            world.Time);

        // Poprzedni obraz przesuwa się razem z tym ciałem, które zajmuje
        // najwięcej ekranu.
        int body = NearestBody(view.Position);
        if (body != pastBody) renderer.ForgetPast();
        BodyAxes axes = world.System.Bodies[body].AxesAt(state.Time);
        Vector3D camera = view.Position - state.Positions[body];
        var effects = new SceneData.Effects(
            crashAge,
            clock,
            2 * view.TanY / (renderer.Height * renderer.Scale),
            (int)(CloudSteps * renderer.Detail),
            (axes.ToWorld(pastRight), axes.ToWorld(pastUp)),
            (camera - axes.ToWorld(pastCamera)).ToSingle(),
            plume,
            Reentry.From(ship, state.RotationOf(ship), crashAge),
            ChangingWeather.At(
                session.Forecast, world.Time - session.WeatherSince),
            smoke.Count,
            smoke.FromAnchor(view.Position - center, shipAxes));
        (pastRight, pastUp) =
            (axes.ToLocal(view.Right), axes.ToLocal(view.Up));
        (pastCamera, pastBody) = (axes.ToLocal(camera), body);
        return effects;
    }

    int NearestBody(Vector3D position)
    {
        int nearest = 0;
        double shortest = double.MaxValue;
        for (int i = 0; i < world.System.Bodies.Length; i++)
        {
            double distance = (position - state.Positions[i]).Length
                - world.System.Bodies[i].Radius;
            if (distance < shortest) (nearest, shortest) = (i, distance);
        }
        return nearest;
    }
}
