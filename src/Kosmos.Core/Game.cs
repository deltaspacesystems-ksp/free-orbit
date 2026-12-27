using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Kosmos.Interface;
using Kosmos.Network;
using Kosmos.Rendering;
using Kosmos.Sound;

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
    const float FarthestFlight = 2e6f, FarthestMap = 3e13f;
    // W promieniach rakiety i w promieniach ciała.
    const float NearestFlight = 2.5f, NearestMap = 1.15f;

    static readonly int[] Warps =
        [1, 2, World.MaxPreciseWarp, 10, 100, 1000, 10_000, World.MaxWarp];

    enum Screen
    {
        Menu,
        Network,
        Flight,
        Paused,
        Arranging,
        Settings,
    }

    // Ciała z mapami i ile szczegółów widać, od największego na ekranie.
    readonly List<(Surface Surface, double Wanted)> seenMaps = [];

    readonly Renderer renderer;
    readonly Content content;
    readonly Music music;
    Track? announced;       // utwór, którego tytuł już się pokazał
    readonly (int Body, int Site)[] launchSites;
    readonly string[] rockets;
    readonly MenuScreen.Choice[] siteChoices, rocketChoices;
    readonly Camera flightCamera = new(yaw: 2.9f, pitch: 0.08f);
    readonly Camera mapCamera = new(yaw: 0.5f, pitch: 0.7f);
    readonly Ui ui;
    readonly MapScreen map;
    readonly MapPanels panels;
    readonly Layout layout;
    readonly string? settingsFile;
    readonly Arranger arranger;
    readonly FlightScreen instruments;
    readonly MenuScreen menu;
    readonly SmokeTrail smoke = new();
    readonly WakeFlow wake = new();
    bool wakeChanged;
    float wakeClock;
    readonly Fleet fleet = new();
    readonly SceneModels models;
    readonly PartMenu partMenu;

    Session session;
    Guest? joining;         // gra, z którą dopiero się łączymy
    string playerName = "Player", address = "";
    string? invitation;     // adres dla innych, gdy to nasza gra w sieci

    World world;
    Craft ship;
    Trajectory path;
    InterpolatedState state;

    Settings settings;
    Screen screen, beforeSettings;
    bool mapOpen;
    int focus;              // numer ciała na środku mapy albo MapScreen.Ship
    Vector3D mapLag;        // ile środkowi obrazu brakuje do tego miejsca, m
    float pathAt;        // kiedy liczono tor, według clock
    int launchSite, rocket;
    (byte[] World, double? Liftoff)? saved;
    double? liftoff;        // czas świata, brak = jeszcze stoi
    Attitude hold;
    double throttle;
    byte stage;             // ile członów gracz kazał odrzucić
    UInt128 switches;       // przełączone części, jak w CraftInput
    double untilTick;       // sekundy gry jeszcze nieprzerobione na takty
    readonly CameraShake shake = new();
    float clock, crashAge;
    float frameTime = 1 / 60f;      // s, uśredniony
    Forecast forecast = Forecast.Cumulus;
    (string Text, float Left) notice = ("", 0);

    // Kierunki na ekranie w poprzedniej klatce i kamera względem środka
    // najbliższego ciała, w jego obracającym się układzie.
    Vector3D pastRight, pastUp, pastCamera;
    int pastBody;

    /// <summary>Przyrządy do dotyku; brak = gra się klawiaturą.</summary>
    public TouchPad? Touch
    {
        get;
        init
        {
            field = value;
            ui.ByTouch = value != null;
        }
    }

    /// <summary>
    /// Pas po lewej i po prawej, który zasłania obudowa, piksele.
    /// </summary>
    public int SideInset { get; set; }

    /// <summary>
    /// Wyspa z kamerą: -1 po lewej, 1 po prawej, 0 = nie ma.
    /// </summary>
    public int IslandSide { get; set; }

    /// <summary>
    /// Czy gra odtwarzacz z innego programu. Muzyka gry wtedy milknie,
    /// a wyspa zostaje dla niego.
    /// </summary>
    public bool OthersPlay
    {
        get;
        set
        {
            field = value;
            SetVolume();
        }
    }

    /// <summary>Najkrótszy czas klatki, s; 0 = dyktuje go ekran.</summary>
    public float ShortestFrame =>
        settings[Option.FrameRate] is > 0 and var rate ? 1f / rate : 0;

    /// <summary>Czy gracz wybrał zakończenie gry.</summary>
    public bool Finished { get; private set; }

    /// <summary>Zaczyna od menu, z pierwszą rakietą na platformie.</summary>
    /// <param name="renderer">Czym rysować.</param>
    /// <param name="content">Zawartość z modów.</param>
    /// <param name="music">Muzyka; gra zmienia tylko jej głośność.</param>
    /// <param name="playerFolder">
    /// Folder na układ przyrządów i ustawienia; brak = nic nie jest
    /// zapamiętywane.
    /// </param>
    public Game(
        Renderer renderer, Content content, Music music,
        string? playerFolder = null)
    {
        this.renderer = renderer;
        this.content = content;
        this.music = music;
        models = new(content);
        renderer.LoadModels(models.All);
        (byte[] stars, byte[] milkyWay) =
            content.Sky?.Read() ?? StarMap.Empty();
        renderer.LoadSky(stars, milkyWay);
        renderer.LoadClouds(content.Clouds?.Read() ?? CloudField.Empty());
        renderer.LoadPlans([.. content.Plans.Values.Select(p => p.Read())]);
        ui = new(renderer);
        map = new(renderer, ui, content.Belt);
        panels = new(ui, map);
        string? FileFor(string name) =>
            playerFolder == null ? null : Path.Combine(playerFolder, name);
        layout = new(FileFor("uklad.json"));
        settingsFile = FileFor("ustawienia.json");
        settings = PlayerFile.Read(
            settingsFile, PlayerJson.Default.Settings) ?? new();
        UseSettings();
        arranger = new(ui, layout);
        instruments = new(ui, arranger, Do);
        partMenu = new(ui, Toggle);
        menu = new(ui, renderer, Do);

        var system = new StarSystem(content.Bodies);
        Body[] bodies = system.Bodies;
        launchSites =
        [
            .. bodies.SelectMany((body, i) => body.LaunchSites
                .Select((_, site) => (i, site)))
                .OrderBy(at => at.i != system.Home),
        ];
        siteChoices =
        [
            .. launchSites.Select(at => Describe(
                bodies[at.Body], bodies[at.Body].LaunchSites[at.Site])),
        ];
        rockets = [.. content.Rockets.Keys];
        rocketChoices = [.. content.Rockets.Values.Select(Describe)];
        StartAlone();
    }

    static MenuScreen.Choice Describe(Body body, LaunchSite site) => new(
        site.Name,
        body.Name,
        site.Orbit > 0
            ? $"orbit at {Readout.Distance(site.Orbit)}, "
                + $"gravity {body.SurfaceGravity:F1} m/s²"
            : $"{Math.Abs(site.Latitude):F1}° "
            + (site.Latitude < 0 ? "S" : "N")
            + $", {Math.Abs(site.Longitude):F1}° "
            + (site.Longitude < 0 ? "W" : "E")
            + $", gravity {body.SurfaceGravity:F1} m/s²");

    static MenuScreen.Choice Describe(Rocket rocket)
    {
        double full = rocket.DryMass + rocket.FuelMass;
        double speed =
            rocket.SpeedFrom(rocket.Liquid.Fuel, rocket.Solid.Fuel);
        return new(
            rocket.Name,
            $"{full / 1000:F0} t",
            $"{rocket.Thrust / 1000:F0} kN, "
                + Readout.Speed(speed));
    }

    [MemberNotNull(
        nameof(session), nameof(world), nameof(ship), nameof(path),
        nameof(state))]
    void StartAlone(double morning = 0.38)
    {
        var fresh = new World(content);
        var (body, site) = launchSites[launchSite];
        fresh.WaitForMorning(body, site, morning);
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
        flightCamera.Distance = flightCamera.DistanceFor(
            ship.Rocket.Look.Length, share: 0.37f);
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
        stage = ship.Input.Stage;
        switches = ship.Input.Switches;
        partMenu.Close();
        untilTick = 0;
        crashAge = 0;
        shake.Rest(ship.Load);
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
            Notify($"Port {Protocol.DefaultPort} is in use");
            return;
        }
        invitation = host.Invitation;
        screen = Screen.Flight;
        Notify($"Others join at {invitation}");
    }

    void Join()
    {
        if (joining != null) return;
        if (string.IsNullOrWhiteSpace(address))
        {
            Notify("Enter a game address");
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
        if (Ui.Typing && command is not (Command.Confirm or Command.Pause))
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
            case Screen.Arranging when command is
                Command.Pause or Command.Confirm:
                FinishArranging();
                break;
            case Screen.Arranging:
                break;
            case Screen.Settings when command is
                Command.Pause or Command.Confirm:
                screen = beforeSettings;
                break;
            case Screen.Settings:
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

    void Arrange() =>
        (screen, arranger.Open) = (Screen.Arranging, true);

    // Licencja CC BY każe podać autora, a gracz chce wiedzieć, co gra.
    void AnnounceTrack()
    {
        Track? track = music.Playing;
        if (track == announced) return;
        announced = track;
        if (track != null && music.Volume > 0)
            Notify($"Playing {track.Title}, {track.Author}");
    }

    void OpenSettings() =>
        (beforeSettings, screen) = (screen, Screen.Settings);

    void DrawSettings()
    {
        Settings before = settings;
        settings = menu.DrawSettings(settings, music, OthersPlay);
        if (ReferenceEquals(settings, before)) return;
        UseSettings();
        if (!PlayerFile.Save(
            settingsFile, settings, PlayerJson.Default.Settings))
            Notify("Could not save the settings");
    }

    void SetVolume() => music.Volume = OthersPlay ? 0 : settings.Loudness;

    void UseSettings()
    {
        ui.Face = Typeface.All[settings.FaceNumber];
        ui.Size = settings[Option.Size] / 100f;
        SetVolume();
        flightCamera.ViewAngle = settings.ViewDegrees;
        renderer.ModelShadowSize = settings[Option.Shadows];
        // Skala dotyczy chmur, a obraz ma ostrość równą jej pierwiastkowi.
        float sharp = settings[Option.Sharpness] / 100f;
        if (sharp > 0) renderer.KeepScale(sharp * sharp);
        else renderer.FreeScale(relaxed: ShortestFrame > 0);
    }

    // Do porównywania ustawień i do zgłaszania, co jest wolne.
    void DrawStatistics()
    {
        if (settings[Option.Statistics] == 0) return;
        ui.Text(
            $"{1 / frameTime:F0} fps, GPU "
                + $"{renderer.GpuMilliseconds:F1} ms, "
                + $"render scale {renderer.Scale * 100:F0}%",
            ui.Width / 2, 52, 7.5f, Palette.Light, Align.Center,
            shadow: 0.7f);
        ui.Text(
            renderer.StageTimes, ui.Width / 2, 66, 7.5f, Palette.Light,
            Align.Center, shadow: 0.7f);
    }

    void FinishArranging()
    {
        (screen, arranger.Open) = (Screen.Flight, false);
        if (!layout.Save()) Notify("Could not save the layout");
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
            case Command.Stage when ship.Rocket.Next != null && !ship.Crashed:
                stage = (byte)(ship.Dropped + 1);
                break;
            case Command.Chutes when !ship.Crashed:
                foreach (PlacedPart chute in FoldedChutes) Toggle(chute);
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
                Notify("Saved");
                break;
            case Command.QuickLoad when session.Shared:
                Notify("Time cannot be turned back in multiplayer");
                break;
            case Command.QuickLoad:
                Load();
                break;
            case Command.Map:
                ToggleMap();
                break;
            case Command.NextFocus when mapOpen:
                Focus((focus + 2) % (world.System.Bodies.Length + 1) - 1);
                break;
            case Command.Pause:
                screen = Screen.Paused;
                break;
        }
    }

    void Toggle(PlacedPart part) =>
        switches ^= UInt128.One << part.Number;

    // Złożyć je można tylko z menu części, żeby drugie dotknięcie w trakcie
    // spadania niczego nie zepsuło.
    PlacedPart[] FoldedChutes =>
        [
            .. ship.Rocket.Placed.Where(part =>
                part.Type.OpenDrag > 0
                && (switches >> part.Number & 1) == 0),
        ];

    void ToggleHold(Attitude wanted) =>
        hold = hold == wanted ? Attitude.Free : wanted;

    void Notify(string text) => notice = (text, NoticeTime);

    void Load()
    {
        if (saved is not { } copy)
        {
            Notify("There is no save");
            return;
        }
        Begin(
            new Host(
                World.Load(content, copy.World), session.Forecast,
                session.WeatherSince, playerName, Chosen),
            copy.Liftoff);
        Notify("Loaded");
    }

    void ToggleMap()
    {
        mapOpen = !mapOpen;
        if (mapOpen)
        {
            Focus(ship.Reference);
            // Mapa otwiera się od strony statku i odjeżdża.
            mapLag = default;
            mapCamera.Distance = 0.3f * MapSize(focus);
        }
        renderer.ForgetPast();
    }

    // Ustawia ciało na środku mapy, tak żeby zmieściła się i orbita statku.
    void Focus(int body)
    {
        Vector3D before = FocusPlace + mapLag;
        focus = body;
        mapLag = before - FocusPlace;
        mapCamera.GlideTo(MapSize(body));
    }

    Vector3D FocusPlace =>
        state.Positions[focus == MapScreen.Ship ? ship.Slot : focus];

    // Z jakiej odległości widać całe ciało, a przy nim orbitę statku, m.
    float MapSize(int body)
    {
        Orbit orbit = ship.Orbit;
        bool circling = ship.Flying && orbit.Closed;
        if (body == MapScreen.Ship)
            return (float)Math.Max(
                ship.Altitude, 20 * ship.Rocket.Look.Length);
        double size = 3.5 * world.System.Bodies[body].Radius;
        return (float)(body == ship.Reference && circling
            ? Math.Max(size, 2.6 * orbit.Apoapsis)
            : size);
    }

    // Środek mapy płynie do wybranego miejsca.
    void GlideMap(float seconds)
    {
        if (mapLag == default) return;
        mapLag *= 1 - Camera.GlidePart(seconds);
        if (mapLag.Length < 1e-3 * mapCamera.Distance) mapLag = default;
        renderer.ForgetPast();
    }

    void Leave()
    {
        screen = Screen.Menu;
        arranger.Open = false;
        StartAlone();
    }

    /// <summary>Zaczyna lot w wybranym miejscu, do prób obrazu.</summary>
    /// <param name="height">Wysokość, m; 0 = na platformie.</param>
    /// <param name="speed">Prędkość na wschód, m/s.</param>
    /// <param name="lean">Kąt nosa do kierunku lotu, rad.</param>
    /// <param name="weather">Pogoda wokół platformy.</param>
    /// <param name="site">Numer platformy, jak w menu.</param>
    /// <param name="star">Sinus wysokości gwiazdy.</param>
    /// <param name="name">Rakieta; brak = pierwsza z listy.</param>
    /// <param name="dropped">Ile członów już odpadło.</param>
    /// <param name="open">Czy wszystkie części są rozłożone.</param>
    internal void Rehearse(
        double height, double speed, double lean, Forecast weather, int site,
        double star, string? name, int dropped, bool open,
        bool burn)
    {
        rocket = Math.Max(Array.IndexOf(rockets, name), 0);
        launchSite = Math.Clamp(site, 0, launchSites.Length - 1);
        forecast = weather;
        StartAlone(star);
        screen = Screen.Flight;
        (stage, switches) =
            ((byte)dropped, open ? UInt128.MaxValue : UInt128.Zero);
        if (dropped > 0 || open)
        {
            Steer(0, default);
            AdvanceWorld(2 * (float)World.Tick);
        }
        throttle = burn ? 1 : 0;
        if (height <= 0) return;
        Vector3D up = ship.Position.Unit, east = ship.Body.EastAt(up);
        if (!burn) ship.Fuel = 0;
        ship.Place(
            ship.Reference, up * (ship.Body.Radius + height),
            ship.Body.GroundVelocityAt(ship.Position) + east * speed);
        ship.Rotation = Turning.Swing(
            ship.Rotation, ship.Nose,
            east * Math.Cos(lean) + up * Math.Sin(lean));
        Enter(world.Time);
        throttle = burn ? 1 : 0;
    }

    /// <summary>Otwiera mapę z tym ciałem na środku.</summary>
    internal void ShowMap(int body, int? target)
    {
        if (!mapOpen) ToggleMap();
        path.Target = target;
        Focus(body);
    }

    /// <summary>Otwiera pauzę albo z niej ustawienia.</summary>
    internal void Show(bool settingsToo)
    {
        screen = Screen.Paused;
        if (settingsToo) OpenSettings();
    }

    /// <summary>Ustawia kamerę lotu, kąty w radianach.</summary>
    internal void Watch(
        float yaw, float pitch, float distance, double aim)
    {
        if (mapOpen)
        {
            // Dodatnia odległość zastępuje tę, którą dobrała mapa.
            mapCamera.Stand(
                yaw, pitch, distance > 0 ? distance : MapSize(focus));
            mapLag = default;
            return;
        }
        flightCamera.Stand(yaw, pitch, distance);
        flightCamera.Aim = aim;
    }

    /// <summary>Przesuwa świat i rysuje jedną klatkę.</summary>
    /// <param name="seconds">Czas od poprzedniej klatki.</param>
    /// <param name="controls">Sterowanie w tej klatce.</param>
    /// <param name="width">Szerokość okna, piksele.</param>
    /// <param name="height">Wysokość okna, piksele.</param>
    public void Frame(
        float seconds, Controls controls, int width, int height)
    {
        frameTime = float.Lerp(
            frameTime, MathF.Max(seconds, 1e-4f), 0.05f);
        seconds = MathF.Min(seconds, LongestFrame);
        ui.Inset = SideInset;
        controls = Touch?.AddTo(controls, seconds) ?? controls;
        notice.Left -= seconds;
        ui.Begin(controls, seconds);
        ContinueJoining();
        MoveCamera(seconds, controls);
        MakeNoise();
        if (!Halted || session.Shared)
        {
            clock = (clock + seconds) % 1000;
            Steer(seconds, screen == Screen.Flight ? controls : default);
            AdvanceWorld(seconds);
            shake.Feel(ship.Crashed ? 0 : ship.Load, seconds);
        }
        if (!renderer.Begin(width, height)) return;
        Render();
        renderer.End();
    }

    // Najgłośniejsza z rakiet; w menu i w pauzie cisza.
    void MakeNoise()
    {
        const float fromMap = 0.35f;    // na mapie tylko w tle
        EngineTone loudest = EngineTone.Silent;
        if (!InMenu && !Halted)
            foreach (Craft craft in world.Crafts)
            {
                double away = flightCamera.Distance
                    + (craft.Position - ship.Position).Length;
                EngineTone tone = craft.Reference == ship.Reference
                    ? EngineTone.Of(craft, away) : EngineTone.Silent;
                if (tone.Level > loudest.Level) loudest = tone;
            }
        music.Engines.Volume = settings[Option.Engines] / 100f;
        music.Engines.Tone = mapOpen
            ? loudest with { Level = loudest.Level * fromMap } : loudest;
    }

    bool InMenu => Behind is Screen.Menu or Screen.Network;

    // Ustawienia otwierają się i z menu, i z pauzy.
    Screen Behind => screen == Screen.Settings ? beforeSettings : screen;

    // W grze w sieci czas i tak płynie dalej.
    bool Halted => Behind is Screen.Paused or Screen.Arranging;

    void MoveCamera(float seconds, in Controls controls)
    {
        if (Halted) return;
        if (InMenu) flightCamera.Drift(MenuDrift * seconds);
        Controls moves = ui.OwnsPointer
            ? controls with { DragX = 0, DragY = 0 }
            : controls;
        if (ui.OwnsWheel) moves = moves with { Zoom = 0 };
        if (mapOpen)
        {
            GlideMap(seconds);
            mapCamera.Move(
                moves,
                focus == MapScreen.Ship
                    ? 5 * ship.Rocket.Look.Length
                    : (float)world.System.Bodies[focus].Radius * NearestMap,
                FarthestMap, seconds);
        }
        else
            flightCamera.Move(
                moves,
                ship.Rocket.Look.Radius * NearestFlight,
                FarthestFlight, seconds);
    }

    void Steer(float seconds, in Controls controls)
    {
        double change = controls.Throttle * seconds * ThrottleSpeed;
        throttle = Math.Clamp(
            (controls.ThrottleAt ?? throttle) + change, 0, 1);
        if (ship.Crashed)
        {
            crashAge += seconds;
            throttle = 0;
        }
        if (controls.Steer != default) hold = Attitude.Free;
        session.Steer(
            new(controls.Steer, throttle, hold, stage, switches));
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
        models.Chutes.Update(world, seconds);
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
        if (world.ModScreen.TakeNotice() is { } news) Notify(news);
    }

    void Render()
    {
        float aspect = (float)renderer.Width / renderer.Height;
        View view = mapOpen
            ? mapCamera.LookAt(
                FocusPlace + mapLag, state.Positions[ship.Slot], aspect)
            : shake.Shaken(
                flightCamera.LookAt(ship, state, aspect),
                InMenu ? 0 : settings[Option.Shake] / 100.0);
        // W menu rakieta stoi na środku tego, co zostaje obok arkusza.
        if (InMenu)
            view = view.Aside(
                -flightCamera.Distance * view.TanX
                    * MenuScreen.SheetWidth / ui.Width);
        SceneData.Effects effects = DescribeEffects(view);
        ModelList drawn = DescribeModels(view, effects.PixelAngle);
        StreamMaps(view.Position, effects.PixelAngle);
        AnnounceTrack();
        renderer.Dazzle =
            settings[Option.Flare] == 0 ? 0 : mapOpen ? 0.08f : 1;
        renderer.Scene(
            SceneData.Describe(
                world, ship, state, view, effects, renderer.MapNumber) with
            {
                BuiltHalf = (float)(models.Built?.Half ?? 0),
                BuiltUp   = models.Built?.Cells ?? default,
                Trees     = settings[Option.Trees],
                Plan      = models.Plan,
            },
            smoke.Describe(
                view.Position - state.Positions[ship.Reference],
                ship.Body.AxesAt(state.Time)),
            fleet.Describe(world, ship, state, view),
            wakeChanged ? wake.Texels : default,
            drawn);
        DrawInterface(view);
        // Na mapie palce mają panele, a ciąg zmienia łuk przy kuli.
        Touch?.Draw(
            ui, screen == Screen.Flight && !ship.Crashed && !mapOpen,
            throttle,
            chutes: ship.Rocket.Next == null && FoldedChutes.Length > 0);
        if (screen == Screen.Flight && !ship.Crashed && !OthersPlay
            && settings[Option.Island] != 0)
            Island.Draw(ui, IslandSide, ship);
        DrawStatistics();
        if (notice.Left > 0)
            ui.Text(
                notice.Text, ui.Width / 2, 96, 9.5f, Palette.Light,
                Align.Center, shadow: 0.5f);
        ui.End();
    }

    ModelList DescribeModels(in View view, double pixelAngle)
    {
        models.List.Begin(view, pixelAngle);
        PlacedPart? hovered = screen == Screen.Flight && !mapOpen
            ? partMenu.Watch(ship, state, view, models)
            : null;
        models.AddSites(world, state, view.Position);
        models.AddCrafts(
            world, ship, state, view.Position, hovered?.Number);
        models.List.Finish();
        return models.List;
    }

    // Punkt mapy ma być nie większy niż piksel w najbliższym miejscu ciała.
    void StreamMaps(Vector3D camera, double pixelAngle)
    {
        Body[] bodies = world.System.Bodies;
        Span<int> order = stackalloc int[bodies.Length];
        SceneData.SortLargestFirst(order, bodies, state.Positions, camera);
        seenMaps.Clear();
        foreach (int number in order)
        {
            Body body = bodies[number];
            if (body.Surface is not { } surface) continue;
            double height = Math.Max(
                (camera - state.Positions[number]).Length - body.Radius, 1);
            seenMaps.Add(
                (surface, 2 * body.Radius / (height * pixelAngle)));
        }
        renderer.StreamMaps(CollectionsMarshal.AsSpan(seenMaps));
        if (renderer.MapTrouble is { } trouble) Notify(trouble);
    }

    void DrawInterface(in View view)
    {
        if (screen == Screen.Menu)
        {
            DrawMenu();
            return;
        }
        if (screen == Screen.Settings)
        {
            DrawSettings();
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
        PredictPath();
        double? missionTime = world.Time - liftoff;
        var flight = new Flight(
            world, ship, path, state.RotationOf(ship), missionTime, mapOpen,
            session.Players);
        if (mapOpen)
        {
            int chosen =
                map.Draw(flight, state, view, focus, mapCamera.Distance);
            int? target = path.Target;
            // Pod listą pauzy byłyby nieczytelne.
            if (screen != Screen.Paused)
                chosen = panels.Draw(flight, state, chosen);
            if (path.Target != target) pathAt = -1;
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
                Arrange, OpenSettings, Leave, () => Finished = true);
        }
        else if (screen == Screen.Arranging)
        {
            instruments.Draw(flight, throttle);
            menu.DrawArranging(layout.Reset);
        }
        else
        {
            throttle = instruments.Draw(flight, throttle);
            if (!mapOpen) partMenu.Draw(ship);
            if (ship.Crashed && crashAge > LossDelay)
                menu.DrawLoss(ship.Damage, Leave);
        }
    }

    // Bez ciągu tor się nie zmienia, więc wystarczy liczyć go rzadziej.
    void PredictPath()
    {
        const float often = 0.25f;      // s
        if (!ship.Flying
            || !ship.Burning && clock - pathAt is >= 0 and < often) return;
        pathAt = clock;
        path.Predict(ship);
    }

    void DrawMenu()
    {
        var before = (rocket, launchSite, forecast);
        menu.DrawMain(
            rocketChoices, ref rocket, siteChoices, ref launchSite,
            ref forecast, content.Errors, () => screen = Screen.Network,
            OpenSettings);
        if (before != (rocket, launchSite, forecast)) StartAlone();
    }

    // Im mocniej hamuje powietrze, tym szybciej rwie się za statkiem,
    // plastry na sekundę.
    static double WakeSpeed(double load) => Math.Min(70 + 14 * load, 280);

    // Symulacja śladu liczy się tylko wtedy, gdy jest co rysować.
    void FlowWake(Reentry reentry)
    {
        double lean = Math.Sqrt(Math.Max(
            1 - reentry.AirFlow.Y * reentry.AirFlow.Y, 0));
        RocketLook look = ship.Rocket.Look;
        double straight = Math.Max(look.Length / (2 * look.Radius) - 1, 0);
        wakeChanged = reentry.Plasma > 0
            && wake.Advance(
                clock - wakeClock, WakeSpeed(ship.Load),
                1 + straight * lean);
        wakeClock = clock;
    }

    // Dolicza też to, co pamiętamy między klatkami: widok i smugę.
    SceneData.Effects DescribeEffects(in View view)
    {
        BodyAxes shipAxes = ship.Body.AxesAt(state.Time);
        Vector3D center = state.Positions[ship.Reference];
        Flames.Fire fire = Flames.Sum(ship);
        var reentry = Reentry.From(ship, state.RotationOf(ship), crashAge);
        FlowWake(reentry);
        smoke.Update(
            ship, state.Positions[ship.Slot] - center, shipAxes, fire,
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
            (int)(settings[Option.Clouds] * renderer.Detail),
            (axes.ToWorld(pastRight), axes.ToWorld(pastUp)),
            (camera - axes.ToWorld(pastCamera)).ToSingle(),
            fire,
            Math.Min(
                Math.Max(ship.Rocket.Engines.Length, 1),
                Flames.MostPerShip),
            reentry,
            ChangingWeather.At(
                session.Forecast, world.Time - session.WeatherSince),
            smoke.Count,
            smoke.FromAnchor(view.Position - center, shipAxes),
            wake.Shift);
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
