using Kosmos.Modding;

namespace Kosmos;

/// <summary>
/// API silnika: cały stan gry bez grafiki. Gra i testy, a w przyszłości
/// serwer i skrypty, używają tylko tego. Ten sam stan i te same wejścia dają
/// ten sam wynik, bo czas płynie stałymi taktami.
/// </summary>
/// <example>
/// <code>
/// var world = new World(Content.Load("mods"));
/// Craft ship = world.Spawn("pionier", body: 1);
/// world.Apply(ship.Id, new CraftInput(Steer: default, Throttle: 1));
/// world.Advance();
/// </code>
/// </example>
public sealed class World
{
    /// <summary>
    /// Długość taktu w sekundach czasu rzeczywistego. W czasie gry to tyle
    /// razy <see cref="Warp"/>.
    /// </summary>
    public const double Tick = 0.02;

    /// <summary>Największe przyspieszenie czasu.</summary>
    public const int MaxWarp = 100_000;

    /// <summary>
    /// Największe przyspieszenie, przy którym statek może pracować silnikiem
    /// albo lecieć w powietrzu.
    /// </summary>
    public const int MaxPreciseWarp = 4;

    /// <summary>Limit statków w jednym świecie.</summary>
    public const int MaxCrafts = 256;

    /// <summary>
    /// Limit odrzuconych członów; przy następnym znika najstarszy.
    /// </summary>
    public const int MostSpent = 16;

    /// <summary>Największy numer statku.</summary>
    internal const int MostId = int.MaxValue
        / (Assembly.MostStages * Assembly.MostParts) - 2;

    const byte SaveFormat = 7;

    // Niżej szuka się budynków i skał, o które można zahaczyć, m.
    internal const double TallestBuilding = 400;

    // Statki bez platformy stają co tyle metrów na wschód od niej.
    const double ParkingStep = 60;

    // Tyle zajętych budynkami miejsc omija, zanim stanie gdziekolwiek.
    const int MostTries = 30;

    // Krótszy krok bez ciągu oznacza uszkodzone dane; bez tej granicy takt
    // nigdy by się nie skończył. Sekundy.
    const double ShortestStep = 1e-3;

    readonly List<Craft> crafts = [];
    readonly Machine[] mods;
    int nextId = 1;
    int warp = 1;

    /// <summary>Świat z ciałami z plików, jeszcze bez statków.</summary>
    public World(Content content)
    {
        Content = content;
        System = new(content.Bodies);
        Obstacles = new(content);
        mods =
        [
            .. content.Code.Select(
                program => new Machine(program, this, ModScreen)),
        ];
    }

    /// <summary>Zawartość gry, z której powstał świat.</summary>
    public Content Content { get; }

    /// <summary>Ciała oraz ich i statków położenia.</summary>
    public StarSystem System { get; }

    /// <summary>Budynki i głazy, o które rozbija się statki.</summary>
    internal Obstacles Obstacles { get; }

    /// <summary>Statki w kolejności dodania.</summary>
    public IReadOnlyList<Craft> Crafts => crafts;

    /// <summary>To, co mody z kodem chcą pokazać na ekranie.</summary>
    public ModScreen ModScreen { get; } = new();

    /// <summary>Mody wyłączone w tym świecie, każdy z powodem.</summary>
    public IEnumerable<string> ModFailures =>
        mods.Select(mod => mod.Failure).OfType<string>();

    /// <summary>Liczba taktów od początku.</summary>
    public long Ticks { get; private set; }

    /// <summary>Czas gry w sekundach.</summary>
    public double Time => System.State.Time;

    /// <summary>
    /// Przyspieszenie czasu, 1 do <see cref="MaxWarp"/>, wspólne dla
    /// wszystkich. Świat sam wraca do 1, gdy któryś statek wymaga dokładności.
    /// </summary>
    public int Warp
    {
        get => warp;
        set => warp = Math.Clamp(value, 1, MaxWarp);
    }

    /// <summary>
    /// Statek dotknął gruntu; <see cref="Craft.Crashed"/> mówi, czy przeżył.
    /// </summary>
    public event Action<Craft>? Touchdown;

    internal void RaiseTouchdown(Craft craft) => Touchdown?.Invoke(craft);

    // Płyta pasa leży na gruncie, trochę wyżej niż on, m.
    const double RunwaySlab = 0.2;

    /// <summary>
    /// Stawia nowy statek na miejscu startu, brzuchem na południe, a gdy jest
    /// zajęte, obok niego.
    /// </summary>
    /// <param name="rocketId">Nazwa pliku rakiety bez ".json".</param>
    /// <param name="body">Numer w <see cref="StarSystem.Bodies"/>.</param>
    /// <param name="site">
    /// Numer w <see cref="Body.LaunchSites"/>. Ciało bez miejsc startu
    /// dostaje statek na równiku, na południku 0.
    /// </param>
    public Craft Spawn(string rocketId, int body, int site = 0) =>
        Spawn(nextId, rocketId, body, site);

    /// <summary>
    /// To samo z numerem statku, który w grze w sieci nadaje gospodarz.
    /// </summary>
    internal Craft Spawn(int id, string rocketId, int body, int site)
    {
        Body ground = System.Bodies[body];
        LaunchSite? start = ground.LaunchSites.ElementAtOrDefault(site);
        Vector3D spot = start?.Direction ?? new(0, 1, 0);
        double orbit = start?.Orbit ?? 0;
        Vector3D[] taken = [.. crafts
            .Where(craft => craft.Reference == body)
            .Select(craft => craft.Position)];
        Craft fresh = Add(id, rocketId);
        // Środek platformy jest zawsze dobry, a obok mogą stać budynki.
        for (int tries = 0; ; tries++)
        {
            Vector3D position = FreePlace(
                ground, ref spot, taken,
                orbit > 0 ? _ => orbit : ground.GroundAt);
            if (start?.Runway != null) position += position.Unit * RunwaySlab;
            if (start?.Runway is { } course && fresh.Hull.Wheels.Length > 1)
                Park(fresh, body, position, course);
            else
                Stand(fresh, body, position, onPad: orbit <= 0);
            if (orbit > 0 || taken.Length == 0 || tries >= MostTries
                || !fresh.TouchedSolids().Any()) return fresh;
            spot = Beside(ground, spot);
        }
    }

    void Stand(Craft craft, int body, Vector3D position, bool onPad)
    {
        Body ground = System.Bodies[body];
        Vector3D up = position.Unit;
        Vector3D east = ground.EastAt(up);
        // Nogi i stateczniki sięgają poniżej podstawy.
        if (onPad) position -= up * craft.Hull.Lowest;
        craft.Place(body, position, onPad
            ? ground.GroundVelocityAt(position)
            : east * Math.Sqrt(ground.Mu / position.Length));
        // Na orbicie nosem do przodu, a na platformie do góry.
        craft.Landed = onPad;
        craft.Rotation = onPad
            ? Turning.FromAxes(east, up, Vector3D.Cross(east, up))
            : Turning.FromAxes(-up, east, Vector3D.Cross(-up, east));
    }

    // Stawia samolot na kołach, nosem wzdłuż pasa.
    void Park(Craft craft, int body, Vector3D position, double course)
    {
        Body ground = System.Bodies[body];
        Vector3D up = position.Unit, east = ground.EastAt(up);
        (double sin, double cos) =
            Portable.SinCos(double.DegreesToRadians(course));
        Vector3D ahead =
            (east * sin + Vector3D.Cross(up, east) * cos).Unit;
        // Koła mogą zwisać różnie nisko, więc kadłub stoi pochylony.
        Hull.Wheel[] wheels =
            [.. craft.Hull.Wheels.OrderBy(wheel => wheel.Axle.Y)];
        static double Below(Hull.Wheel wheel) =>
            wheel.Axle.Z + wheel.Radius;
        Hull.Wheel rear = wheels[0], front = wheels[^1];
        double apart = front.Axle.Y - rear.Axle.Y;
        double lean = apart > 0.1
            ? (Below(front) - Below(rear)) / apart : 0;
        Vector3D nose = (ahead + up * lean).Unit;
        Vector3D belly = (up * -1 + ahead * lean).Unit;
        double height = (Below(rear) - lean * rear.Axle.Y)
            / Math.Sqrt(1 + lean * lean);
        position += up * height;
        craft.Place(body, position, ground.GroundVelocityAt(position));
        craft.Landed = true;
        craft.Rotation = Turning.FromAxes(
            Vector3D.Cross(nose, belly), nose, belly);
    }

    // Następne miejsce w rzędzie na południe.
    static Vector3D Beside(Body ground, Vector3D spot) => (spot
        + Vector3D.Cross(new(0, 0, -1), spot).Unit
            * (ParkingStep / ground.Radius)).Unit;

    // Najbliższe miejsce z dala od statków w taken, na wysokości height,
    // względem środka ciała. Każdy statek zajmuje najwyżej jedno, więc
    // pętla się kończy.
    Vector3D FreePlace(
        Body ground, ref Vector3D spot, Vector3D[] taken,
        Func<Vector3D, double> height)
    {
        BodyAxes axes = ground.AxesAt(Time);
        while (true)
        {
            Vector3D place = axes.ToWorld(spot).Unit
                * (ground.Radius + height(spot));
            if (!Array.Exists(
                taken, other => (other - place).Length < ParkingStep / 2))
                return place;
            spot = Beside(ground, spot);
        }
    }

    /// <summary>
    /// Usuwa statek razem z jego numerem i z członami, które odrzucił.
    /// </summary>
    /// <returns>False, gdy nie ma statku o tym numerze.</returns>
    public bool Remove(int craftId)
    {
        int removed = crafts.FindIndex(craft => craft.Id == craftId);
        if (removed < 0) return false;
        RemoveSpent(craft => craft.Parent == craftId);
        removed = crafts.FindIndex(craft => craft.Id == craftId);
        RemoveAt(removed);
        return true;
    }

    // Gracz, który przyspiesza czas, nie czeka, aż człon za nim spłonie.
    void RemoveSpent(Predicate<Craft> which)
    {
        for (int i = crafts.Count - 1; i >= 0; i--)
            if (crafts[i].Parent != 0 && which(crafts[i])) RemoveAt(i);
    }

    /// <summary>Dodaje człon, który statek właśnie odrzuca.</summary>
    /// <param name="ship">Statek tuż przed odrzuceniem.</param>
    internal void Release(Craft ship)
    {
        Vector3D velocity = ship.Velocity;
        for (int i = 0; i < ship.Rocket.Spent.Length; i++)
        {
            if (crafts.Count(craft => craft.Parent != 0) >= MostSpent)
                RemoveAt(crafts.FindIndex(craft => craft.Parent != 0));
            if (crafts.Count == MaxCrafts) return;
            // Numery ujemne nie zderzą się z tymi od gospodarza.
            Add(
                -((ship.Id * Assembly.MostStages + ship.Dropped)
                    * Assembly.MostParts + i),
                ship.RocketId).BreakOff(ship, i, velocity);
        }
    }

    void RemoveAt(int removed)
    {
        crafts.RemoveAt(removed);
        System.RemoveCraft(removed);
        for (int i = removed; i < crafts.Count; i++) crafts[i].Index = i;
    }

    /// <summary>Statek o podanym numerze albo null.</summary>
    public Craft? Find(int craftId) =>
        crafts.Find(craft => craft.Id == craftId);

    /// <summary>
    /// Przesuwa czas do najbliższego poranka na miejscu startu. Wołać przed
    /// dodaniem statków. Gdy ciało się nie obraca, nie robi nic.
    /// </summary>
    /// <param name="body">Numer w <see cref="StarSystem.Bodies"/>.</param>
    /// <param name="site">Numer w <see cref="Body.LaunchSites"/>.</param>
    /// <param name="morning">
    /// Sinus wysokości, na którą ma wejść gwiazda; ujemny = noc.
    /// </param>
    public void WaitForMorning(int body, int site, double morning = 0.38)
    {
        const int stepsPerDay = 240;
        Body ground = System.Bodies[body];
        if (ground.Spin is not { } spin) return;
        int star = Array.FindIndex(System.Bodies, b => b.Light != null);
        Vector3D spot = ground.LaunchSites[site].Direction;
        NBody state = System.State;
        double StarHeight() => Vector3D.Dot(
            ground.AxesAt(Time).ToWorld(spot),
            (state.Positions[star] - state.Positions[body]).Unit);

        // Od poranka do poranka na Merkurym mijają trzy obroty. Dłużej nie
        // ma co czekać, bo za kołem polarnym poranka może nie być.
        double before = StarHeight();
        for (int i = 0; i < stepsPerDay * 3.2; i++)
        {
            double left = Math.Abs(spin.Day) / stepsPerDay;
            while (left > 0)
            {
                double step = Math.Min(left, state.SafeStep());
                Step(step);
                left -= step;
            }
            double now = StarHeight();
            if (now > before && before < morning && now >= morning) return;
            before = now;
        }
    }

    Craft Add(int id, string rocketId)
    {
        if (crafts.Count == MaxCrafts)
            throw new InvalidOperationException(
                $"The craft limit is {MaxCrafts}.");
        var craft = new Craft(this, crafts.Count, id, rocketId);
        System.AddCraft();
        crafts.Add(craft);
        nextId = Math.Max(nextId, id + 1);
        return craft;
    }

    /// <summary>
    /// Ustawia sterowanie statku. Dane mogą pochodzić z sieci, więc wartości
    /// spoza zakresu są przycinane, a bezsensowne zerowane.
    /// </summary>
    /// <returns>False, gdy nie ma statku o tym numerze.</returns>
    public bool Apply(int craftId, CraftInput input)
    {
        if (Find(craftId) is not { Parent: 0 } craft) return false;
        craft.Input = input.Sanitized();
        return true;
    }

    /// <summary>Przesuwa świat o jeden takt.</summary>
    public void Advance()
    {
        RunMods();
        // Odrzucony człon trafia na koniec tej samej listy, a czasem
        // wypycha z niej najstarszy.
        foreach (Craft craft in crafts.ToArray()) craft.FollowStaging();

        double left = Tick * Warp;
        while (left > 0)
        {
            bool precise = crafts.Exists(
                craft => craft.Parent == 0 && craft.NeedsPrecision);
            if (!precise && Warp > MaxPreciseWarp)
                RemoveSpent(craft => craft.NeedsPrecision);
            precise = crafts.Exists(craft => craft.NeedsPrecision);
            if (precise && Warp > MaxPreciseWarp)
            {
                Warp = 1;
                break;
            }
            double seconds = precise ? Math.Min(left, Tick) : CoastStep(left);
            // W próżni obrót idzie w czasie gracza, żeby przy przyspieszonym
            // czasie dało się celować.
            foreach (Craft craft in crafts)
                craft.Turn(precise ? seconds : seconds / Warp);
            Step(seconds);
            left -= seconds;
        }
        Ticks++;
    }

    void RunMods()
    {
        if (mods.Length == 0) return;
        foreach (Craft craft in crafts) craft.Pushed = default;
        ModScreen.Clear();
        foreach (Machine mod in mods)
        {
            bool worked = mod.Failure == null;
            mod.Tick();
            if (worked && mod.Failure != null) ModScreen.Notify(mod.Failure);
        }
    }

    double CoastStep(double left)
    {
        double step = Math.Min(left, System.State.SafeStep());
        foreach (Craft craft in crafts)
            step = Math.Min(step, craft.CoastLimit);
        return Math.Max(step, Math.Min(left, ShortestStep));
    }

    void Step(double seconds)
    {
        foreach (Craft craft in crafts) craft.BeforeStep(seconds);
        System.State.Step(seconds, AddCraftForces);
        foreach (Craft craft in crafts) craft.AfterStep(seconds);
        // shortcut: przy przyspieszonym czasie statki się przenikają;
        // szukać spotkania w czasie, gdy dojdzie dokowanie.
        if (seconds > Tick) return;
        for (int i = 0; i < crafts.Count; i++)
            for (int j = i + 1; j < crafts.Count; j++)
                Craft.Collide(crafts[i], crafts[j]);
    }

    void AddCraftForces(
        Vector3D[] positions, Vector3D[] velocities, Vector3D[] accelerations)
    {
        foreach (Craft craft in crafts)
            accelerations[craft.Slot] +=
                craft.Acceleration(positions, velocities);
    }

    /// <summary>
    /// Pełny stan w bajtach: zapis gry i migawka dla klienta sieciowego.
    /// </summary>
    public byte[] Save()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(SaveFormat);
        writer.Write(Content.Fingerprint);
        writer.Write(Ticks);
        writer.Write(Warp);
        writer.Write(Time);
        writer.Write(crafts.Count);
        foreach (Craft craft in crafts) craft.Write(writer);

        NBody state = System.State;
        for (int i = 0; i < state.Positions.Length; i++)
        {
            writer.Write(state.Positions[i]);
            writer.Write(state.Velocities[i]);
        }
        foreach (Machine mod in mods) mod.Write(writer);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>
    /// Odtwarza świat z <see cref="Save"/>. Wymaga tych samych modów.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// Dane są uszkodzone albo pochodzą z innej wersji lub innych modów.
    /// </exception>
    public static World Load(Content content, byte[] data)
    {
        try
        {
            return Read(content, new BinaryReader(new MemoryStream(data)));
        }
        catch (Exception e) when (e is EndOfStreamException
            or FormatException or InvalidOperationException
            or ArgumentException or OverflowException
            or UnsupportedException or ModStoppedException)
        {
            throw new InvalidDataException("the save is damaged", e);
        }
    }

    static World Read(Content content, BinaryReader reader)
    {
        if (reader.ReadByte() != SaveFormat)
            throw new InvalidDataException(
                    "the save is from another version of the game");
        if (reader.ReadString() != content.Fingerprint)
            throw new InvalidDataException(
                "the save was made with another set of mods");

        var world = new World(content)
        {
            Ticks = reader.ReadInt64(),
            Warp  = reader.ReadInt32(),
        };
        double time = reader.ReadFinite();
        int craftCount = reader.ReadInt32();
        for (int i = 0; i < craftCount; i++) world.ReadCraft(reader);

        NBody state = world.System.State;
        for (int i = 0; i < state.Positions.Length; i++)
        {
            state.Positions[i]  = reader.ReadVector3D();
            state.Velocities[i] = reader.ReadVector3D();
        }
        state.Time = time;
        foreach (Machine mod in world.mods) mod.Read(reader);
        return world;
    }

    void ReadCraft(BinaryReader reader)
    {
        int id = reader.ReadInt32();
        string rocketId = reader.ReadString();
        if (!Content.Rockets.ContainsKey(rocketId))
            throw new InvalidDataException("unknown rocket");
        if (id is 0 or > MostId or < -(MostId + 1) * Assembly.MostStages
                * Assembly.MostParts
            || Find(id) != null)
            throw new InvalidDataException("bad craft number");
        Add(id, rocketId).Read(reader);
    }
}
