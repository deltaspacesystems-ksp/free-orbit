using System.Numerics;
using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>
/// Smuga dymu za rakietą. To tylko obraz: świat o niej nie wie, więc nie
/// wpływa na lot, zapisy ani grę w sieci.
/// </summary>
/// <remarks>
/// Smuga to łańcuch węzłów. Każdy jest porcją spalin, która hamuje, wciągając
/// powietrze, przez co się rozszerza, a potem płynie z wiatrem. Wszystko jest
/// w układzie ciała, więc smuga obraca się razem z planetą. Spaliny, które
/// uderzyły w grunt, rozlewają się pierścieniami: razem to jeden obłok.
/// </remarks>
// shortcut: jedna smuga, statku gracza; w grze w sieci każdy statek dostanie
// własną.
sealed class SmokeTrail
{
    /// <summary>Największa liczba węzłów naraz.</summary>
    public const int MaxNodes = Groups * GroupNodes;

    /// <summary>
    /// Liczba kul wokół grup węzłów na początku opisu dla shadera.
    /// </summary>
    public const int Groups = 16;       // jak SMOKE_GROUPS w smoke.glsl

    const int GroupNodes = 15;          // jak GROUP_NODES w smoke.glsl

    /// <summary>
    /// Liczba obłoków na gruncie, które mieszczą się w opisie za kulami.
    /// </summary>
    // shortcut: przy czwartym miejscu startu znika najstarszy obłok.
    public const int Pads = 3;          // jak SMOKE_PADS w smoke.glsl

    /// <summary>Liczba pierścieni opisujących przekrój obłoku.</summary>
    public const int Rings = 16;        // jak PAD_RINGS w smoke.glsl

    /// <summary>Długość opisu jednego obłoku.</summary>
    public const int PadSize = 4 + Rings;

    const int Header = Groups + Pads * PadSize;
    const double PadWidth = 200;        // m, dalej powstaje osobny obłok
    const double PadLifetime = 45;      // s, tyle razy e rzednie obłok

    const double Entrainment = 0.2;     // jak szybko strumień wciąga powietrze
    const double CalmSpeed = 3;         // m/s, wolniejszy już się nie wyróżnia
    const double Opacity = 520;         // m² dymu z kilograma paliwa
    const double Densest = 0.5;         // 1/m
    const double Lifetime = 200;        // s, tyle razy e słabnie dym
    const double Forgotten = 4;         // po tylu czasach życia znika
    const double LongestGap = 0.25;     // s między węzłami

    // Nisko nad gruntem strumień szybko się zmienia, więc węzły idą gęściej.
    const double RingGap = 0.09;        // s
    const double RingHeight = 60;       // w promieniach dyszy
    const double Rise = 0.8;            // m/s, dym jest cieplejszy od powietrza

    // Poniżej tej gęstości powietrza (kg/m³) dym się nie skrapla.
    const double ThinAir = 0.06;

    // Ułamek pędu, który po uderzeniu w grunt zostaje strumieniowi
    // płynącemu na boki.
    const double WallJet = 0.8;

    // Promień nasypu w stosunku do jego wysokości, jak w budynki.py.
    const double MoundWidth = 3.2;

    // Porcja spalin w chwili opuszczenia dyszy, względem środka ciała.
    readonly record struct Node(
        Vector3D Start,
        Vector3D Direction,
        Vector3D Wind,
        double Speed,
        double Amount,      // m² dymu na metr smugi
        double Flow,        // m² dymu na sekundę
        double Born,
        int Pad,            // numer obłoku, gdy strumień sięga gruntu, lub 0
        bool Linked);       // czy ciągnie się od poprzedniego węzła

    // Pierścień dymu na gruncie.
    readonly record struct Ring(
        double Reach,       // m od środka obłoku
        double Radius,      // m, połowa grubości
        double Height,      // m nad gruntem
        double Density,     // 1/m
        double Speed);      // m/s, na zewnątrz

    readonly List<Node> nodes = [];     // od najstarszego
    readonly List<int> airborne = [];   // numery węzłów w locie, od nowych
    readonly List<Ring> rings = [];     // od najdalszego, jednego obłoku
    readonly Vector4[] packed = new Vector4[Header + 2 * MaxNodes];

    Body? body;
    Vector3D anchor, anchorWind, padOrigin;
    double anchorBorn, exitRadius, smokiness, now;
    bool burning;
    int pads;                           // ile obłoków już powstało
    Node head;                          // dym, który właśnie opuszcza dyszę

    /// <summary>Liczba węzłów do narysowania.</summary>
    public int Count => airborne.Count;

    /// <summary>Zapomina całą smugę, na przykład po nowym starcie.</summary>
    public void Clear()
    {
        nodes.Clear();
        airborne.Clear();
        burning = false;
        pads = 0;
    }

    /// <summary>Dokłada dym i usuwa ten, który już się rozwiał.</summary>
    /// <param name="craft">Statek, za którym ciągnie się smuga.</param>
    /// <param name="nozzle">Dysza względem środka ciała, m.</param>
    /// <param name="axes">Osie ciała w tej chwili.</param>
    /// <param name="fire">Ogień silników.</param>
    /// <param name="time">Czas świata, s.</param>
    public void Update(
        Craft craft,
        Vector3D nozzle,
        in BodyAxes axes,
        Flames.Fire fire,
        double time)
    {
        nozzle = axes.ToLocal(nozzle);
        if (craft.Body != body || time < now) Clear();
        body = craft.Body;
        now = time;
        (exitRadius, smokiness) = (fire.Exit, fire.Smoke);
        nodes.RemoveAll(node => now - node.Born > Forgotten * Lifetime);

        Extend(craft, nozzle, -axes.ToLocal(craft.Nose));
        FindAirborne();
    }

    // Dokłada to, co przez ostatnią klatkę wyleciało z dyszy.
    void Extend(Craft craft, Vector3D nozzle, Vector3D direction)
    {
        double air = body!.AirDensity(nozzle.Length - body.Radius);
        if (!craft.Burning || air < ThinAir / 10)
        {
            burning = false;
            return;
        }
        if (nodes.Count == 0) DropAnchor(nozzle);
        head = Emit(craft, nozzle, direction, air);
        if (!burning || NeedsNode(nozzle))
        {
            if (nodes.Count == MaxNodes - 1) RemoveLeastVisible();
            nodes.Add(head);
        }
        burning = true;
    }

    Node NodeAt(int number) => number < nodes.Count ? nodes[number] : head;

    // Węzły na gruncie należą do obłoku. Wyjątkiem jest ten, do którego
    // dochodzi słup dymu z góry.
    void FindAirborne()
    {
        airborne.Clear();
        bool aboveInAir = false;
        for (int number = nodes.Count - (burning ? 0 : 1);
            number >= 0; number--)
        {
            bool grounded = Grounded(NodeAt(number));
            if (!grounded || aboveInAir) airborne.Add(number);
            aboveInAir = !grounded && NodeAt(number).Linked;
        }
    }

    // Droga w kierunku lotu spalin do gruntu, m.
    double ToGround(Vector3D start, Vector3D direction)
    {
        double falling = -Dot(direction, start.Unit);
        return falling > 0.05
            ? Math.Max(HeightOf(start) / falling, 0)
            : double.MaxValue;
    }

    bool Grounded(Node node) =>
        node.Pad > 0 && TravelAt(now - node.Born, node.Speed)
            > ToGround(node.Start, node.Direction);

    // Numer obłoku, do którego dołączą te spaliny, albo 0, gdy powietrze
    // zatrzyma je przed gruntem.
    int PadFor(Vector3D nozzle, Vector3D direction, double speed)
    {
        double way = ToGround(nozzle, direction);
        double farthest =
            exitRadius * (Math.Sqrt(speed / CalmSpeed) - 1) / Entrainment;
        if (way > farthest) return 0;
        Vector3D impact = nozzle + direction * way;
        if (pads == 0 || (impact - padOrigin).Length > PadWidth)
        {
            padOrigin = impact;
            pads++;
        }
        return pads;
    }

    // Punkt, względem którego liczy się wzór kłębów; płynie z wiatrem.
    void DropAnchor(Vector3D position)
    {
        anchor = position;
        anchorWind = WindAt(position);
        anchorBorn = now;
    }

    bool NeedsNode(Vector3D nozzle)
    {
        Node last = nodes[^1];
        double moved = (nozzle - last.Start).Length;
        double height = HeightOf(nozzle);
        double gap =
            height < RingHeight * exitRadius ? RingGap : LongestGap;
        return now - last.Born > gap || moved > 30 * exitRadius;
    }

    // Wiatr na ciele, którego biegun północny to -Z.
    Vector3D WindAt(Vector3D position) =>
        EastAt(position) * (body!.Atmosphere?.Wind ?? 0);

    static Vector3D EastAt(Vector3D position) =>
        Cross(-BodyAxes.Fixed.South, position).Unit;

    double HeightOf(Vector3D position) =>
        position.Length - body!.Radius - body.GroundAt(position);

    Node Emit(
        Craft craft, Vector3D nozzle, Vector3D direction, double air)
    {
        double speed = craft.AirVelocity.Length;
        double exhaust = craft.Rocket.ExhaustVelocity;
        double flow =
            craft.Rocket.Thrust / exhaust * craft.Input.Throttle;
        double smoke = Opacity * smokiness * flow * Math.Min(air / ThinAir, 1);
        double relative = Math.Max(exhaust - speed, 200);
        return new(
            nozzle,
            direction,
            WindAt(nozzle),
            relative,
            smoke / Math.Max(speed, 25),
            smoke,
            now,
            PadFor(nozzle, direction, relative),
            burning);
    }

    // Usuwa węzeł, którego brak zmieni najmniej: ma bliskich sąsiadów
    // w porównaniu z własną szerokością.
    void RemoveLeastVisible()
    {
        int least = 1;
        double smallest = double.MaxValue;
        for (int i = 1; i < nodes.Count - 1; i++)
        {
            Node node = nodes[i];
            double gap = (nodes[i + 1].Start - nodes[i - 1].Start).Length;
            double change = gap / RadiusAt(now - node.Born, node.Speed);
            if (change >= smallest) continue;
            smallest = change;
            least = i;
        }
        Node next = nodes[least + 1];
        bool linked = next.Linked && nodes[least].Linked;
        nodes[least + 1] = next with { Linked = linked };
        nodes.RemoveAt(least);
    }

    // Promień porcji spalin po czasie age: najpierw rządzi pęd strumienia
    // (r³ = r0³ + 3aUr0²t), a gdy ucichnie, zawirowania powietrza.
    double RadiusAt(double age, double speed)
    {
        double start = exitRadius;
        double jet = Math.Cbrt(
            start * start * start
            + 3 * Entrainment * speed * start * start * age);
        double calm = start * Math.Sqrt(speed / CalmSpeed);
        return Math.Min(jet, calm) + 0.9 * Math.Pow(age, 0.75);
    }

    // Droga, jaką porcja przeleciała, zanim powietrze ją zatrzymało.
    double TravelAt(double age, double speed)
    {
        double turbulence = 0.9 * Math.Pow(age, 0.75);
        double jet = RadiusAt(age, speed) - turbulence;
        return (jet - exitRadius) / Entrainment;
    }

    /// <summary>
    /// Kamera względem początku wzoru kłębów, m.
    /// </summary>
    /// <param name="camera">Kamera względem środka ciała, m.</param>
    /// <param name="axes">Osie ciała w tej chwili.</param>
    public Vector3 FromAnchor(Vector3D camera, in BodyAxes axes)
    {
        Vector3D drift = anchorWind * (now - anchorBorn);
        return (camera - axes.ToWorld(anchor + drift)).ToSingle();
    }

    /// <summary>
    /// Opisuje smugę dla shadera, w układzie bloku Smoke z smoke.glsl:
    /// kule wokół grup, obłoki na gruncie, a potem węzły od najmłodszego.
    /// </summary>
    /// <param name="camera">Kamera względem środka ciała, m.</param>
    /// <param name="axes">Osie ciała w tej chwili.</param>
    public ReadOnlySpan<Vector4> Describe(
        Vector3D camera, in BodyAxes axes)
    {
        for (int i = 0; i < Count; i++) DescribeNode(i, camera, axes);
        for (int group = 0; group * GroupNodes < Count; group++)
            packed[group] = Surround(group, Count);
        for (int i = 0; i < Pads; i++)
            DescribePad(
                pads - i, camera, axes,
                packed.AsSpan(Groups + i * PadSize, PadSize));
        return packed.AsSpan(0, Header + 2 * Count);
    }

    void DescribeNode(int i, Vector3D camera, in BodyAxes axes)
    {
        int number = airborne[i];
        Node node = NodeAt(number);
        double age = now - node.Born;
        double radius = RadiusAt(age, node.Speed);
        double travel = Math.Min(
            TravelAt(age, node.Speed),
            ToGround(node.Start, node.Direction));
        Vector3D place = node.Start + node.Direction * travel
            + node.Wind * age + node.Start.Unit * (Rise * age);
        bool linked = node.Linked && !Grounded(node)
            && i < Count - 1 && airborne[i + 1] == number - 1;
        double density = node.Amount / (Math.PI * radius * radius)
            * Math.Exp(-age / Lifetime) * Condensed(age);
        packed[Header + 2 * i] =
            new((axes.ToWorld(place) - camera).ToSingle(), (float)radius);
        packed[Header + 2 * i + 1] = new(
            (float)Math.Min(density, Densest), linked ? 1 : 0, (float)age, 0);
    }

    // Dopóki spaliny świecą, są przezroczyste. Dymem stają się za płomieniem.
    static double Condensed(double age) =>
        1 - Math.Exp(-Math.Pow(age / 1.1, 3));

    // Obłok wokół średniego miejsca uderzenia. Każda porcja spalin to
    // pierścień, a shader dostaje przekrój w równych odstępach od środka.
    void DescribePad(
        int pad, Vector3D camera, in BodyAxes axes, Span<Vector4> into)
    {
        rings.Clear();
        Vector3D sum = default;
        foreach (Node node in nodes)
        {
            if (pad <= 0 || node.Pad != pad || !Grounded(node)) continue;
            rings.Add(RingOf(node, out Vector3D middle));
            sum += middle;
        }
        into.Clear();
        into[1].W = -1;                 // znak dla shadera, że nic tu nie ma
        if (rings.Count == 0) return;

        Vector3D center = sum * (1.0 / rings.Count);
        double nearest = rings[^1].Reach, farthest = rings[0].Reach;
        into[0] = new(
            (axes.ToWorld(center) - camera).ToSingle(), (float)nearest);
        into[1] = new(axes.ToWorld(center.Unit).ToSingle(), (float)farthest);
        DescribeDeck(center, axes, into);
        int inner = rings.Count - 1;
        for (int i = 0; i < Rings; i++)
        {
            double part = i / (Rings - 1.0);
            double reach = nearest + (farthest - nearest) * part;
            while (inner > 1 && rings[inner - 1].Reach < reach) inner--;
            into[4 + i] =
                Between(rings[inner], rings[Math.Max(inner - 1, 0)], reach);
        }
    }

    // Nasyp pod rakietą i kanał, którym ucieka płomień. Kanały wszystkich
    // kosmodromów biegną z północy na południe.
    void DescribeDeck(
        Vector3D center, in BodyAxes axes, Span<Vector4> into)
    {
        double deck = body!.GroundAt(center) - body.TerrainAt(center);
        if (deck <= 0.1) return;
        Vector3 along = axes.ToWorld(
            Cross(EastAt(center), center).Unit).ToSingle();
        into[2] = new((float)deck, (float)(MoundWidth * deck), 0, 0);
        into[3] = new(along, deck > 2 ? 1 : 0);
    }

    static Vector4 Between(Ring near, Ring far, double reach)
    {
        double gap = far.Reach - near.Reach;
        float part = gap > 1e-6
            ? (float)Math.Clamp((reach - near.Reach) / gap, 0, 1)
            : 1;
        return Vector4.Lerp(Pack(near), Pack(far), part);
    }

    static Vector4 Pack(Ring ring) => new(
        (float)ring.Radius, (float)ring.Height,
        (float)ring.Density, (float)ring.Speed);

    // Porcja spalin rozlana po gruncie. middle to środek jej pierścienia.
    Ring RingOf(Node node, out Vector3D middle)
    {
        double age = now - node.Born;
        double radius = RadiusAt(age, node.Speed);
        double way = ToGround(node.Start, node.Direction);
        double reach = (TravelAt(age, node.Speed) - way) * WallJet;

        // Przechylona rakieta spycha strumień w swoją stronę.
        Vector3D up = node.Start.Unit;
        Vector3D along = node.Direction - up * Dot(node.Direction, up);
        middle = node.Start + node.Direction * way + node.Wind * age
            + along * (1.5 * reach);

        // Ile dymu wpływa w pierścień, tyle z niego wypływa.
        double wide = 1 + Entrainment * TravelAt(age, node.Speed) / exitRadius;
        double speed = node.Speed / (wide * wide);
        double area = Math.Tau * Math.Max(reach, radius) * 2 * radius;
        double density = Math.Min(node.Flow / (speed * area), Densest)
            * Math.Exp(-age / PadLifetime) * Condensed(age);
        return new(
            reach, radius, 0.35 * radius + Rise * age, density, speed);
    }

    // Kula wokół grupy węzłów i pierwszego z następnej, bo sięga do niego
    // ostatnia kapsuła.
    Vector4 Surround(int group, int count)
    {
        int first = group * GroupNodes;
        int last = Math.Min(first + GroupNodes, count - 1);
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        for (int i = first; i <= last; i++)
        {
            Vector4 node = packed[Header + 2 * i];
            var center = new Vector3(node.X, node.Y, node.Z);
            low = Vector3.Min(low, center - new Vector3(node.W));
            high = Vector3.Max(high, center + new Vector3(node.W));
        }
        return new((low + high) / 2, (high - low).Length() / 2);
    }
}
