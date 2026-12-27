using System.Numerics;
using static Kosmos.Vector3D;

namespace Kosmos;

// Dotykanie gruntu, budynków, skał i innych statków.
public sealed partial class Craft
{
    /// <summary>
    /// Największa prędkość, z jaką statek może w coś uderzyć, m/s.
    /// </summary>
    public const double SafeTouchdown = 12;

    // Szybciej kadłub rozpruwa się o ziemię, m/s; przy lekkim dotknięciu,
    // na przykład ogonem o pas, znosi więcej.
    const double SafeSlide = 40, SafeScrape = 110, LightTouch = 2;

    // Opór toczenia i pełny hamulec, część nacisku na koło.
    const double Rolling = 0.02, Braking = 0.4;

    // Skręt przedniego koła na postoju, rad, i prędkość, przy której
    // maleje o połowę, m/s.
    const double WheelTurn = 0.5, WheelTurnSpeed = 12;

    // Statek zasypia, gdy tyle taktów prawie się nie rusza.
    const int CalmTicks = 25;
    const double CalmSpeed = 0.15, CalmSpin = 0.02;     // m/s, rad/s

    // Stół startowy jest twardy tylko od góry, do takiej głębokości, m.
    const double DeckDepth = 1;

    // Co tyle metrów sprawdza się drogę między budynkami i najwyżej tyle
    // razy na takt.
    const double SweepStep = 0.75;
    const int MostSweeps = 24;

    // Rozstaw punktów, z których liczy się nachylenie gruntu, m.
    const double SlopeStep = 0.5;

    readonly List<Contact> touches = [];
    Hull? hull;
    Rocket? hullRocket;
    UInt128 hullSwitches;
    int calm;

    // Jak i gdzie stoi, w układzie ciała; ważne, gdy resting.
    bool resting;
    Vector3D restSpot;
    Quaternion restRotation;
    UInt128 restSwitches;

    /// <summary>Kształt do zderzeń w obecnym stanie części.</summary>
    internal Hull Hull
    {
        get
        {
            if (hull != null && ReferenceEquals(hullRocket, Rocket)
                && hullSwitches == Input.Switches) return hull;
            (hullRocket, hullSwitches) = (Rocket, Input.Switches);
            return hull = new(Rocket, IsOn, world.Content.Models);
        }
    }

    // Statek, który stoi, czeka uśpiony, aż coś się zmieni.
    void WakeIfNeeded()
    {
        if (!Landed || Crashed) return;
        bool reshaped = resting && restSwitches != Input.Switches;
        if (Parked && !reshaped) return;
        Wake();
    }

    void Wake() => (Landed, resting, calm) = (false, false, 0);

    void Rest()
    {
        if (resting) return;
        BodyAxes axes = Axes;
        restSpot = axes.ToLocal(Position);
        restRotation = Turning.Combine(
            Quaternion.Conjugate(AsRotation(axes)), Rotation);
        restSwitches = Input.Switches;
        resting = true;
    }

    void FollowGround()
    {
        BodyAxes axes = Axes;
        Vector3D position = axes.ToWorld(restSpot);
        State.Positions[Slot] = State.Positions[Reference] + position;
        State.Velocities[Slot] = State.Velocities[Reference]
            + Body.GroundVelocityAt(position);
        Rotation = Turning.Combine(AsRotation(axes), restRotation);
        spin = default;
    }

    static Quaternion AsRotation(in BodyAxes axes) =>
        Turning.FromAxes(axes.East, axes.Meridian, axes.South);

    // Zatrzymuje na gruncie wrak.
    void LieDown()
    {
        spin = default;
        State.Velocities[Slot] = State.Velocities[Reference]
            + Body.GroundVelocityAt(Position);
        Land();
    }

    void Land()
    {
        if (Landed) return;
        Landed = true;
        resting = false;
        world.RaiseTouchdown(this);
    }

    void Hit(Damage damage)
    {
        if (!Crashed) Damage = damage;
    }

    /// <summary>Sprawdza, czego statek dotknął w tym kroku.</summary>
    /// <param name="seconds">Długość kroku.</param>
    void Collide(double seconds)
    {
        if (Body.Gas != null || Crashed)
        {
            if (Height > 0) return;
            if (Body.Gas != null) Hit(Damage.Pressure);
            LieDown();
            return;
        }
        double moved = SurfaceVelocity.Length * seconds;
        // Pod tą wysokością mogą być budynki, m.
        if (Altitude - Body.HighestGround
            > Hull.Reach + moved + World.TallestBuilding) return;

        BodyAxes axes = Axes;
        Vector3D place = axes.ToLocal(Position);
        FindTouches(axes, ref place, moved);
        if (touches.Count == 0)
        {
            calm = 0;
            return;
        }
        // Po dotknięciu ziemi linki wiotczeją i czasza gaśnie w sekundę;
        // inaczej wiatr ciągnąłby kapsułę bez końca.
        Filled = Math.Max(Filled - seconds, 0);
        Mover ship = MoverIn(axes, SurfaceVelocity), ground = default;
        var (into, along) =
            Contacts.Speed(touches, ship, ground, default);
        if (into > SafeTouchdown
            || along > (into < LightTouch ? SafeScrape : SafeSlide))
        {
            Hit(Damage.Impact);
            if (Height <= Hull.Reach) LieDown();
            return;
        }
        Contacts.Solve(touches, ref ship, ref ground, default);
        place += Contacts.Shift(touches);
        Vector3D position = axes.ToWorld(place);
        State.Positions[Slot] = State.Positions[Reference] + position;
        State.Velocities[Slot] = State.Velocities[Reference]
            + Body.GroundVelocityAt(position) + axes.ToWorld(ship.Velocity);
        spin = Turning.RotateBack(Rotation, axes.ToWorld(ship.Spin))
            .ToSingle();

        bool still = !Burning && Pushed == default
            && ship.Velocity.Length < CalmSpeed
            && ship.Spin.Length < CalmSpin;
        calm = still ? calm + 1 : 0;
        if (calm >= CalmTicks) Land();
    }

    // Opis ruchu do zderzenia, w osiach axes.
    Mover MoverIn(in BodyAxes axes, Vector3D velocity)
    {
        Balance balance = Balance;
        return new()
        {
            Velocity  = axes.ToLocal(velocity),
            Spin      = axes.ToLocal(Turning.Rotate(Rotation, From(spin))),
            Nose      = axes.ToLocal(Nose),
            Lightness = 1 / Mass,
            EasyPitch = 1 / balance.Pitch,
            EasyRoll  = 1 / balance.Roll,
        };
    }

    // Miejsca dotyku w układzie ciała. Gdy statek przeleciałby przez
    // budynek, cofa go tam, gdzie go dotknął.
    void FindTouches(in BodyAxes axes, ref Vector3D place, double moved)
    {
        touches.Clear();
        Vector3D nose = axes.ToLocal(Nose);
        Vector3D center = nose * Balance.Center;
        TouchGround(axes, place, center);

        List<Obstacles.Solid> solids = world.Obstacles.Near(
            Body, place, Hull.Reach + moved);
        if (solids.Count == 0) return;
        Vector3D back = axes.ToLocal(SurfaceVelocity).Unit * -moved;
        int steps =
            Math.Clamp((int)(moved / SweepStep), 0, MostSweeps - 1);
        int onGround = touches.Count;
        for (int i = steps; i >= 0; i--)
        {
            Vector3D there = place + back * ((double)i / (steps + 1));
            TouchSolids(axes, there, center, solids);
            if (touches.Count == onGround) continue;
            if (i > 0) place = there;
            return;
        }
    }

    void TouchGround(in BodyAxes axes, Vector3D place, Vector3D center)
    {
        if (Height > Hull.Reach + 1) return;
        foreach (Vector3D point in Hull.Points)
        {
            Vector3D off = axes.ToLocal(Turning.Rotate(Rotation, point));
            Vector3D spot = place + off, up = spot.Unit;
            double altitude = spot.Length - Body.Radius;
            double depth = Body.GroundAt(spot) - altitude;
            if (depth <= 0) continue;
            double terrain = Body.TerrainAt(spot);
            bool deck = depth > terrain - altitude;
            if (deck && depth > DeckDepth)
            {
                depth = terrain - altitude;
                deck = false;
                if (depth <= 0) continue;
            }
            Vector3D normal = deck ? up : SlopeAt(spot, up, terrain);
            touches.Add(new(off - center, normal, depth * Dot(normal, up)));
        }
        foreach (Hull.Wheel wheel in Hull.Wheels)
        {
            Vector3D off =
                axes.ToLocal(Turning.Rotate(Rotation, wheel.Axle));
            Vector3D spot = place + off, up = spot.Unit;
            double terrain = Body.GroundAt(spot);
            double depth =
                terrain - (spot.Length - Body.Radius) + wheel.Radius;
            if (depth > 0)
                touches.Add(Rolled(
                    wheel, off - up * wheel.Radius - center, up, depth,
                    axes));
        }
    }

    // Czy któreś koło stoi na ziemi, na pasie albo na stole.
    bool IsOnWheels()
    {
        const double slack = 0.3;       // m, na płytę pasa
        if (Hull.Wheels.Length == 0 || Height > 2 * Hull.Reach) return false;
        BodyAxes axes = Axes;
        Vector3D place = axes.ToLocal(Position);
        foreach (Hull.Wheel wheel in Hull.Wheels)
        {
            Vector3D spot =
                place + axes.ToLocal(Turning.Rotate(Rotation, wheel.Axle));
            if (spot.Length - Body.Radius - Body.GroundAt(spot)
                < wheel.Radius + slack) return true;
        }
        return false;
    }

    // Dotyk koła: toczy się tam, gdzie patrzy nos, a przednie skręca za
    // drążkiem. Hamulce puszczają pod ciągiem.
    Contact Rolled(
        in Hull.Wheel wheel, Vector3D spot, Vector3D normal, double depth,
        in BodyAxes axes)
    {
        double turn = wheel.Steers
            ? Input.Steer.Z * WheelTurn * Math.Sign(
                    wheel.Axle.Y - Balance.Center)
                / (1 + SurfaceVelocity.Length / WheelTurnSpeed)
            : 0;
        Vector3D ahead = axes.ToLocal(Turning.Rotate(
            Rotation, new Vector3D(-turn, 1, 0)));
        ahead -= normal * Dot(ahead, normal);
        // Statek stojący na ogonie nie toczy się nigdzie.
        return ahead.Length < 0.3
            ? new(spot, normal, depth)
            : new(
                spot, normal, depth, ahead.Unit,
                Input.Throttle > 0 ? Rolling : Braking);
    }

    // Kierunek prostopadły do gruntu w tym miejscu.
    Vector3D SlopeAt(Vector3D spot, Vector3D up, double terrain)
    {
        Vector3D aside = Cross(
            up, Math.Abs(up.Z) < 0.9 ? new(0, 0, 1) : new(1, 0, 0)).Unit;
        Vector3D across = Cross(up, aside);
        double first = Body.TerrainAt(spot + aside * SlopeStep) - terrain;
        double second = Body.TerrainAt(spot + across * SlopeStep) - terrain;
        return (up * SlopeStep - aside * first - across * second).Unit;
    }

    void TouchSolids(
        in BodyAxes axes, Vector3D place, Vector3D center,
        List<Obstacles.Solid> solids)
    {
        foreach (Hull.Ball ball in Hull.Balls)
        {
            Vector3D off =
                axes.ToLocal(Turning.Rotate(Rotation, ball.Center));
            Vector3D middle = place + off;
            foreach (Obstacles.Solid solid in solids)
            {
                if (!solid.IsNear(middle, ball.Radius)
                    || solid.Nearest(middle, ball.Radius) is not { } spot)
                    continue;
                Vector3D away = middle - spot;
                double gap = away.Length;
                if (gap < 1e-9 || Obstacles.HasArmsAt(Body, spot)) continue;
                touches.Add(new(
                    spot - place - center, away / gap, ball.Radius - gap));
            }
        }
        foreach (Hull.Wheel wheel in Hull.Wheels)
        {
            Vector3D middle =
                place + axes.ToLocal(Turning.Rotate(Rotation, wheel.Axle));
            foreach (Obstacles.Solid solid in solids)
            {
                if (!solid.IsNear(middle, wheel.Radius)
                    || solid.Nearest(middle, wheel.Radius) is not { } spot)
                    continue;
                Vector3D away = middle - spot;
                double gap = away.Length;
                if (gap > 1e-9 && !Obstacles.HasArmsAt(Body, spot))
                    touches.Add(Rolled(
                        wheel, spot - place - center,
                        OverStep(away / gap, middle.Unit),
                        wheel.Radius - gap, axes));
            }
        }
    }

    // Opona przetacza się przez próg, na przykład łączenie płyt pasa,
    // zamiast uderzać w jego krawędź.
    static Vector3D OverStep(Vector3D away, Vector3D up)
    {
        const double low = 0.85;        // próg do 15% promienia koła
        return Dot(away, up) > low ? up : away;
    }

    /// <summary>
    /// Budynki, w których statek tkwi głębiej, niż wynika z nierówności
    /// stołu.
    /// </summary>
    internal IEnumerable<string> TouchedSolids()
    {
        BodyAxes axes = Axes;
        Vector3D place = axes.ToLocal(Position);
        foreach (Obstacles.Solid solid
            in world.Obstacles.Near(Body, place, Hull.Reach))
        {
            touches.Clear();
            TouchSolids(axes, place, default, [solid]);
            if (touches.Exists(touch => touch.Depth > 0.15))
                yield return $"{solid.Name} "
                    + $"{touches.Max(touch => touch.Depth):F2} m";
        }
    }

    /// <summary>Zderza dwa statki.</summary>
    /// <param name="first">Jeden z nich.</param>
    /// <param name="second">Drugi.</param>
    internal static void Collide(Craft first, Craft second)
    {
        NBody state = first.State;
        Vector3D apart = state.Positions[second.Slot]
            - state.Positions[first.Slot];
        double reach = first.Hull.Reach + second.Hull.Reach;
        if (first.Crashed || second.Crashed
            || first.Landed && second.Landed) return;
        Vector3D moved = (state.Velocities[second.Slot]
            - state.Velocities[first.Slot]) * World.Tick;
        double near = reach + moved.Length;
        if (Dot(apart, apart) > near * near)
        {
            LetGo(first, second);
            return;
        }

        List<Contact> touches = first.touches;
        // Szybko mijające się statki mogłyby przeskoczyć przez siebie, więc
        // sprawdza się też drogę z tego taktu.
        int steps =
            Math.Clamp((int)(moved.Length / SweepStep), 0, MostSweeps - 1);
        for (int i = steps; i >= 0; i--)
        {
            Vector3D there = apart - moved * ((double)i / (steps + 1));
            touches.Clear();
            if (Dot(there, there) <= reach * reach)
                FindTouches(first, second, there);
            if (touches.Count == 0) continue;
            apart = there;
            break;
        }
        if (touches.Count == 0)
        {
            LetGo(first, second);
            return;
        }
        Vector3D between = apart + second.Nose * second.Balance.Center
            - first.Nose * first.Balance.Center;
        // Dysza następnego członu wychodzi z wnętrza odrzuconego.
        if (first.Leaves(second) || second.Leaves(first)) return;

        // Prędkości liczy się względem pierwszego, żeby nie gubić cyfr.
        Vector3D shared = state.Velocities[first.Slot];
        Mover one = first.MoverIn(BodyAxes.Fixed, default);
        Mover two = second.MoverIn(
            BodyAxes.Fixed, state.Velocities[second.Slot] - shared);
        if (Contacts.Speed(touches, one, two, between).Into > SafeTouchdown)
        {
            first.Hit(Damage.Impact);
            second.Hit(Damage.Impact);
        }
        Contacts.Solve(touches, ref one, ref two, between);
        Vector3D shift = Contacts.Shift(touches) / 2;
        first.Shove(shared + one.Velocity, one.Spin, shift);
        second.Shove(shared + two.Velocity, two.Spin, -shift);
    }

    // Miejsca dotyku dwóch statków odległych o apart, względem środka masy
    // pierwszego.
    static void FindTouches(Craft first, Craft second, Vector3D apart)
    {
        List<Contact> touches = first.touches;
        Vector3D center = first.Nose * first.Balance.Center;
        second.Hull.Touch(
            first.Hull.Feelers,
            p => Turning.RotateBack(
                second.Rotation, Turning.Rotate(first.Rotation, p) - apart),
            (spot, away, depth) => touches.Add(new(
                apart + Turning.Rotate(second.Rotation, spot) - center,
                Turning.Rotate(second.Rotation, away).Unit, depth)));
        first.Hull.Touch(
            second.Hull.Feelers,
            p => Turning.RotateBack(
                first.Rotation, Turning.Rotate(second.Rotation, p) + apart),
            (spot, away, depth) => touches.Add(new(
                Turning.Rotate(first.Rotation, spot) - center,
                Turning.Rotate(first.Rotation, -away).Unit, depth)));
        KeepDeepest(touches);
    }

    // Tyle miejsc wystarcza, żeby bryły się o siebie oparły.
    static void KeepDeepest(List<Contact> touches)
    {
        const int most = 48;
        if (touches.Count <= most) return;
        Contact[] deepest =
            [.. touches.OrderByDescending(touch => touch.Depth).Take(most)];
        touches.Clear();
        touches.AddRange(deepest);
    }

    // Czy to człon, który jeszcze nie wysunął się z tego statku.
    // Gdy pali się dalej i go dogania, już się zderzają.
    bool Leaves(Craft ship)
    {
        const double pushedBack = 0.3;      // m
        return Parent == ship.Id && !apart
            && Dot(State.Positions[Slot] - State.Positions[ship.Slot],
                    ship.Nose)
                < Rocket.Floor - ship.Rocket.Floor + pushedBack;
    }

    static void LetGo(Craft first, Craft second)
    {
        if (first.Leaves(second)) first.apart = true;
        if (second.Leaves(first)) second.apart = true;
    }

    void Shove(Vector3D velocity, Vector3D turning, Vector3D shift)
    {
        Wake();
        State.Velocities[Slot] = velocity;
        State.Positions[Slot] += shift;
        spin = Turning.RotateBack(Rotation, turning).ToSingle();
    }
}
