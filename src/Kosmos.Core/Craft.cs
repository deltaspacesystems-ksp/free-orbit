using System.Numerics;
using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Co zniszczyło statek.</summary>
public enum Damage : byte
{
    /// <summary>Nic, jest cały.</summary>
    None,

    /// <summary>Uderzenie w grunt albo w coś twardego.</summary>
    Impact,

    /// <summary>Przegrzanie w powietrzu.</summary>
    Heat,

    /// <summary>Kadłub złamany naporem powietrza z boku.</summary>
    Stress,

    /// <summary>Ciśnienie w głębi planety gazowej.</summary>
    Pressure,
}

/// <summary>
/// Jeden statek. Położenie i prędkość podaje względem ciała odniesienia. Nos
/// to lokalne +Y, a skrzydła leżą w płaszczyźnie XY.
/// </summary>
public sealed partial class Craft
{
    // Czasza napełnia się na drodze ośmiu swoich średnic (T. W. Knacke).
    const double FillDistance = 8;

    // Największe przyspieszenie od spadochronu, m/s².
    const double ChuteLoad = 45;

    static readonly Vector3D NoseAxis = new(0, 1, 0);

    const double TurnRate = 0.25;           // rad/s przy pełnym sterze
    const double TurnResponse = 5;          // 1/s, jak szybko łapie obrót
    const double FastestSpin = 20;          // rad/s, dalej by się rozpadł

    // Silniczki rozpędzają obrót pustej rakiety o tyle rad/s w sekundę,
    // a pełną, cięższą, wolniej.
    const double ThrusterTurn = 0.12;

    const double GimbalResponse = 12;       // 1/s, jak szybko idzie dysza
    const double SlowestHeading = 2;        // m/s, wolniej kierunek skacze
    const double PushOff = 2;               // m/s, tak rozchodzą się człony
    const double AutopilotGain = 2.5;       // pełny ster od 0.4 rad błędu
    const double PrecisionFloor = 2000;     // m, dolna granica nad gruntem
    const double ShortestCoast = 0.5;       // s
    const double StandardGravity = 9.80665; // m/s²

    // Słabszy ciąg, na przykład jonowy, nie wymaga krótkich kroków, m/s².
    const double GentlePush = 0.01;

    readonly World world;

    // Ustalane przed krokiem i stałe w jego trakcie.
    Vector3D push;
    double stepMass, steering;              // steering: 0 do 1
    Vector3 spin;
    bool apart;                             // odsunął się już od statku
    double solid;                           // kg, w chwili ostatniego kroku
    bool lit;                               // czy paliwo stałe już się pali
    int piece;                              // numer w Rocket.Spent statku

    internal Craft(World world, int index, int id, string rocketId)
    {
        this.world = world;
        Index = index;
        Id = id;
        RocketId = rocketId;
        Rocket = world.Content.Rockets[rocketId];
        Fuel = Rocket.FuelMass;
        solid = Rocket.Solid.Fuel;
        Charge = Rocket.Battery.Capacity;
        stepMass = Mass;
    }

    /// <summary>Stały numer statku w tym świecie.</summary>
    public int Id { get; }

    /// <summary>Nazwa pliku rakiety bez ".json".</summary>
    public string RocketId { get; }

    /// <summary>Rakieta w tym, co z niej zostało po odrzuceniu członów.
    /// </summary>
    public Rocket Rocket { get; private set; }

    /// <summary>
    /// Numer statku, od którego odpadł ten człon; 0 = to nie odrzucony
    /// człon. Taki leci już tylko sam, bez sterowania.
    /// </summary>
    public int Parent { get; private set; }

    /// <summary>Wychylenie dysz, od -1 do 1: X w stronę lokalnego +X, Y
    /// w stronę +Z.</summary>
    public Vector2 Gimbal { get; private set; }

    /// <summary>
    /// Ukos dysz tego silnika w układzie statku: przesunięcie na X i Z na
    /// metr wysokości; 0 = stoją prosto.
    /// </summary>
    internal Vector2 SwivelOf(PlacedPart engine) =>
        IsFiring(engine.Type)
            ? Gimbal * (float)engine.Type.GimbalSine : default;

    /// <summary>Ile członów już odrzucono.</summary>
    public int Dropped { get; private set; }

    /// <summary>
    /// Czy część jest przełączona ze stanu początkowego, na przykład
    /// rozłożony panel.
    /// </summary>
    public bool IsOn(PlacedPart part) => Input.Switched(part.Number);

    /// <summary>Jak bardzo napełniły się spadochrony, 0 do 1.</summary>
    public double Filled { get; private set; }

    /// <summary>
    /// Prędkość punktu statku względem powietrza, m/s, na osiach świata.
    /// </summary>
    /// <param name="point">Punkt w układzie statku, m.</param>
    internal Vector3D AirVelocityAt(Vector3D point) => AirVelocity
        + Turning.Rotate(Rotation, Cross(
            From(spin), point - NoseAxis * Balance.Center));

    /// <summary>Ostatnio ustawione sterowanie.</summary>
    public CraftInput Input { get; internal set; }

    /// <summary>Obrót z układu statku do świata.</summary>
    public Quaternion Rotation { get; internal set; } = Quaternion.Identity;

    /// <summary>Paliwo, kg.</summary>
    public double Fuel { get; internal set; }

    /// <summary>Ile z niego to paliwo stałe, kg.</summary>
    public double Solid => Math.Min(solid, Fuel);

    /// <summary>Czy stoi na gruncie.</summary>
    public bool Landed { get; internal set; }

    /// <summary>Co go zniszczyło.</summary>
    public Damage Damage { get; internal set; }

    /// <summary>Czy jest zniszczony. Wrak dalej leci, aż spadnie.</summary>
    public bool Crashed => Damage != Damage.None;

    /// <summary>
    /// Temperatura najgorętszego miejsca poszycia, K. Powyżej
    /// <see cref="Rocket.HeatLimit"/> statek się rozpada.
    /// </summary>
    public double SkinTemperature { get; internal set; } = Heating.Ambient;

    /// <summary>
    /// Numer ciała, względem którego podawane są położenie i prędkość.
    /// Grawitacja zawsze liczy wszystkie ciała.
    /// </summary>
    public int Reference { get; internal set; }

    /// <summary>Który to statek w <see cref="World.Crafts"/>.</summary>
    internal int Index { get; set; }

    /// <summary>Numer cząstki w <see cref="NBody"/>.</summary>
    public int Slot => State.Mu.Length + Index;

    /// <summary>Ciało odniesienia.</summary>
    public Body Body => world.System.Bodies[Reference];

    /// <summary>Położenie względem środka ciała odniesienia, m.</summary>
    public Vector3D Position =>
        State.Positions[Slot] - State.Positions[Reference];

    /// <summary>Prędkość względem ciała odniesienia, m/s.</summary>
    public Vector3D Velocity =>
        State.Velocities[Slot] - State.Velocities[Reference];

    /// <summary>Orbita chwilowa wokół ciała odniesienia.</summary>
    public Orbit Orbit => Orbit.From(Position, Velocity, Body.Mu);

    /// <summary>
    /// Prędkość względem gruntu, m/s. Różni się od <see cref="Velocity"/>
    /// o obrót ciała, na równiku Ziemi 465 m/s.
    /// </summary>
    public Vector3D SurfaceVelocity =>
        Velocity - Body.GroundVelocityAt(Position);

    /// <summary>Prędkość względem powietrza, m/s.</summary>
    public Vector3D AirVelocity =>
        SurfaceVelocity - Body.WindAt(Position);

    /// <summary>Wysokość podstawy nad poziomem morza, m.</summary>
    public double Altitude => Position.Length - Body.Radius;

    /// <summary>Wysokość podstawy nad gruntem pod statkiem, m.</summary>
    public double Height =>
        Altitude - Body.GroundAt(Axes.ToLocal(Position));

    /// <summary>Gęstość powietrza wokół statku, kg/m³.</summary>
    public double AirDensity => Body.AirDensity(Altitude);

    /// <summary>Prędkość w stosunku do prędkości dźwięku.</summary>
    public double Mach =>
        Body.AirAt(Altitude) is { Density: > 0 } air
            ? AirVelocity.Length / air.SoundSpeed
            : 0;

    /// <summary>Napór powietrza ½ρv², Pa.</summary>
    public double DynamicPressure =>
        0.5 * AirDensity * Dot(AirVelocity, AirVelocity);

    /// <summary>
    /// Ciepło wnikające w najgorętsze miejsce poszycia, W/m².
    /// </summary>
    public double HeatFlux => Heating.Flux(
        Rocket.Look.Radius, NoseFirst, AirVelocity.Length,
        AirDensity, SkinTemperature);

    /// <summary>
    /// Przeciążenie: ile razy ziemską grawitację czuje załoga. W swobodnym
    /// spadku zero.
    /// </summary>
    public double Load => (Parked
        ? Body.SurfaceGravity
        : Acceleration(State.Positions, State.Velocities).Length)
        / StandardGravity;

    /// <summary>Masa z paliwem, kg.</summary>
    public double Mass => Rocket.DryMass + Fuel;

    /// <summary>
    /// O ile silnik może jeszcze zmienić prędkość, m/s (wzór Ciołkowskiego).
    /// </summary>
    public double DeltaV =>
        Rocket.SpeedFrom(Fuel - Solid, Solid);

    /// <summary>Czy pracuje jakiś silnik.</summary>
    public bool Burning => Steady || Throttled;

    /// <summary>Czy pali się paliwo stałe. Zapala je pierwszy ciąg, a potem
    /// ani ciąg, ani brak prądu go nie gasi.</summary>
    internal bool Steady =>
        Solid > 0 && !Crashed && (lit || Input.Throttle > 0 && Powered);

    /// <summary>Czy pracują silniki, którymi steruje ciąg.</summary>
    internal bool Throttled =>
        Input.Throttle > 0 && Fuel > Solid && !Crashed && Powered;

    /// <summary>Czy ten silnik pracującego członu teraz pali.</summary>
    internal bool IsFiring(PartType engine) =>
        engine.Solid ? Steady : Throttled;

    /// <summary>Ciąg w tej chwili, N.</summary>
    public double ThrustNow => Now(motor => motor.Thrust);

    /// <summary>Zużycie paliwa w tej chwili, kg/s.</summary>
    internal double FlowNow => Now(motor => motor.Flow);

    // Siła w bok przy pełnym wychyleniu dysz, N.
    double SideNow => Now(motor => motor.Side);

    // Suma po silnikach, które pracują, każdy ze swoim ciągiem.
    double Now(Func<Motor, double> what) =>
        (Throttled ? what(Rocket.Liquid) * Input.Throttle : 0)
            + (Steady ? what(Rocket.Solid) : 0);

    /// <summary>Czy leci: ani nie stoi, ani nie jest rozbity.</summary>
    public bool Flying => !Landed && !Crashed;

    /// <summary>Kierunek nosa.</summary>
    public Vector3D Nose => ToWorld(NoseAxis);

    /// <summary>
    /// Czy jest tak nisko, że liczy się ruch względem gruntu, a nie orbita.
    /// </summary>
    public bool NearGround => Altitude < Floor;

    /// <summary>
    /// Prędkość, według której się steruje, m/s: nisko względem gruntu,
    /// wyżej względem środka ciała.
    /// </summary>
    public Vector3D Heading => NearGround ? SurfaceVelocity : Velocity;

    /// <summary>
    /// Czy bez ciągu będzie krążyć: orbita się zamyka i omija atmosferę
    /// oraz góry.
    /// </summary>
    public bool InOrbit => Flying && Orbit is { Closed: true } orbit
        && orbit.Periapsis - Body.Radius
            > Math.Max(Body.AtmosphereTop, Body.HighestGround);

    /// <summary>Siła z modów na ten takt, N, w osiach świata.</summary>
    internal Vector3D Pushed { get; set; }

    // Stoi na ciele i porusza się razem z nim.
    bool Parked => Landed && !Burning && Pushed == default;

    // Poniżej tej wysokości krok musi być krótki.
    double Floor => Math.Max(
        Body.AtmosphereTop, Body.HighestGround + PrecisionFloor);

    BodyAxes Axes => Body.AxesAt(State.Time);

    // Cosinus kąta między nosem a kierunkiem lotu.
    double NoseFirst => Dot(Nose, AirVelocity.Unit);

    /// <summary>
    /// Czy potrzebny jest krótki krok: blisko gruntu, w powietrzu albo pod
    /// ciągiem.
    /// </summary>
    internal bool NeedsPrecision =>
        !Parked && (HardBurn || NearGround || Pushed != default);

    bool HardBurn => Burning
        && ThrustNow > GentlePush * Mass;

    /// <summary>
    /// Najdłuższy krok w sekundach, który nie przeskoczy atmosfery ani gruntu.
    /// </summary>
    internal double CoastLimit => Parked
        ? double.MaxValue
        : Math.Max((Altitude - Floor) / Velocity.Length, ShortestCoast);

    NBody State => world.System.State;

    Vector3D ToWorld(Vector3D local) =>
        Turning.Rotate(Rotation, local).Unit;

    /// <summary>Przestawia statek w locie.</summary>
    /// <param name="body">Numer nowego ciała odniesienia.</param>
    /// <param name="position">Położenie względem jego środka, m.</param>
    /// <param name="velocity">Prędkość względem niego, m/s.</param>
    public void Place(int body, Vector3D position, Vector3D velocity)
    {
        State.Positions[Slot]  = State.Positions[body] + position;
        State.Velocities[Slot] = State.Velocities[body] + velocity;
        Reference = body;
        Landed = false;
    }

    /// <summary>
    /// Ster, który obraca nos w podaną stronę; do wstawienia w
    /// <see cref="CraftInput.Steer"/>.
    /// </summary>
    public Vector3 SteerTo(Vector3D direction)
    {
        Vector3D target = Turning.RotateBack(Rotation, direction.Unit);
        Vector3D axis = Cross(NoseAxis, target);
        // Cel dokładnie z przodu albo dokładnie z tyłu nie wyznacza osi.
        if (axis.Length < 1e-6)
            return target.Y >= 0 ? default : Vector3.UnitX;
        double angle = Portable.Atan2(axis.Length, target.Y);
        // Szybciej niż da się wyhamować na pozostałym kącie nie wolno, bo
        // ciężka rakieta przeleciałaby za cel.
        Balance balance = Balance;
        double brake = (HelperLimit(balance).X
            + Math.Abs(GimbalLimit(balance))) / balance.Pitch;
        double steer = Math.Min(
            angle * AutopilotGain, Math.Sqrt(brake * angle) / TurnRate);
        return (axis.Unit * Math.Min(steer, 1)).ToSingle();
    }

    Balance Balance => Balance.Of(Rocket, Fuel);

    // Największy moment od wychylonych dysz, N·m.
    double GimbalLimit(in Balance balance) =>
        SideNow * (balance.Center - Rocket.GimbalHeight);

    // Największe momenty silniczków i klap w powietrzu na osiach statku,
    // N·m.
    // shortcut: siły silniczków i klap nie spychają statku w bok; doliczyć,
    // gdy będą miały swoje miejsca na kadłubie.
    Vector3D HelperLimit(in Balance balance)
    {
        Balance empty = Balance.Of(Rocket, 0);
        double flaps = DynamicPressure
            * Aerodynamics.FlapVolume(Rocket, balance.Center);
        double pitch = ThrusterTurn * empty.Pitch + flaps;
        // Klapy są blisko osi, więc wokół niej dają mniejszy moment.
        double roll = ThrusterTurn * empty.Roll
            + flaps * Rocket.Look.Radius / Rocket.Look.Length;
        return new(pitch, roll, pitch);
    }

    // Stabilizator: moment, który doprowadza obrót do zadanego i odpiera
    // powietrze, ale nie większy, niż mają stery. Pierwsze pracują dysze,
    // a silniczki i klapy dokładają resztę.
    Vector3D SteeringTorque(
        in Balance balance, Vector3D turning, Vector3D air, double seconds)
    {
        double response = (1 - Portable.Exp(-TurnResponse * seconds)) / seconds;
        Vector3D lacking =
            (From(WantedSteer()) * TurnRate - turning) * response;
        Vector3D wanted = new Vector3D(
            lacking.X * balance.Pitch,
            lacking.Y * balance.Roll,
            lacking.Z * balance.Pitch) - air;
        double nozzles = GimbalLimit(balance);
        SwivelTo(
            nozzles == 0 ? default
                : new(wanted.Z / nozzles, -wanted.X / nozzles, 0),
            seconds);
        Vector3D turned = new(-Gimbal.Y * nozzles, 0, Gimbal.X * nozzles);
        Vector3D limit = HelperLimit(balance), left = wanted - turned;
        Vector3D helped = new(
            Math.Clamp(left.X, -limit.X, limit.X),
            Math.Clamp(left.Y, -limit.Y, limit.Y),
            Math.Clamp(left.Z, -limit.Z, limit.Z));
        steering = Math.Max(
            Math.Abs(helped.X), Math.Abs(helped.Z)) / limit.X;
        return turned + helped;
    }

    // Siłowniki prowadzą dysze do zadanego wychylenia, nie dalej niż do
    // oporu.
    void SwivelTo(Vector3D wanted, double seconds)
    {
        double part = 1 - Portable.Exp(-GimbalResponse * seconds);
        double far = Math.Max(wanted.Length, 1);
        Gimbal = new(
            (float)(Gimbal.X + (wanted.X / far - Gimbal.X) * part),
            (float)(Gimbal.Y + (wanted.Y / far - Gimbal.Y) * part));
    }

    // Kierunek ciągu przy obecnym wychyleniu dysz.
    Vector3D PushAxis()
    {
        double thrust = ThrustNow;
        double share = thrust > 0 ? SideNow / thrust : 0;
        double x = Gimbal.X * share, z = Gimbal.Y * share;
        return Turning.Rotate(
            Rotation, new(x, Math.Sqrt(1 - x * x - z * z), z));
    }

    /// <summary>
    /// Obraca statek wokół środka masy: momentami powietrza i sterów, a po
    /// zniszczeniu samego powietrza.
    /// </summary>
    internal void Turn(double seconds)
    {
        steering = 0;
        WakeIfNeeded();
        if (Landed)
        {
            spin = default;
            Gimbal = default;
            return;
        }
        Balance balance = Balance;
        Vector3D turning = From(spin);
        Vector3D torque = FeelAir(AirVelocity, Body.AirAt(Altitude)).Torque;
        if (!Crashed && Powered && Parent == 0)
            torque += SteeringTorque(balance, turning, torque, seconds);

        // Równania Eulera; walec ma dwa jednakowe momenty bezwładności.
        double lead = (balance.Pitch - balance.Roll) * turning.Y;
        turning += new Vector3D(
            (torque.X + lead * turning.Z) / balance.Pitch,
            torque.Y / balance.Roll,
            (torque.Z - lead * turning.X) / balance.Pitch) * seconds;
        double speed = turning.Length;
        if (speed > FastestSpin) turning *= FastestSpin / speed;
        spin = turning.ToSingle();
        if (speed < 1e-6) return;

        // Położenie statku to jego podstawa, a obraca się wokół środka masy.
        Vector3D center = NoseAxis * balance.Center;
        Vector3D before = Turning.Rotate(Rotation, center);
        Rotation = Turning.Turn(
            Rotation, turning.Unit, turning.Length * seconds);
        State.Positions[Slot] +=
            before - Turning.Rotate(Rotation, center);
    }

    // Siła i moment powietrza przy takiej prędkości względem niego.
    AirPush FeelAir(Vector3D flow, in Air air)
    {
        double center = Balance.Center;
        flow = Turning.RotateBack(Rotation, flow);
        AirPush hull =
            Aerodynamics.On(Rocket, flow, From(spin), air, center);
        double drag = OpenDrag;
        if (drag == 0) return hull;
        double arm = Rocket.Look.Length - center;
        Vector3D there = flow + Cross(From(spin), NoseAxis * arm);
        // Taśmy hamujące puszczają, zanim szarpnie mocniej niż tyle.
        double pull = Math.Min(
            0.5 * air.Density * there.Length * drag * Filled * Filled,
            ChuteLoad * Mass / Math.Max(there.Length, 1));
        return hull.With(there * -pull, arm);
    }

    void FillChutes(double seconds)
    {
        double widest = 0;
        if (Input.Switches != 0)
            foreach (PlacedPart part in Rocket.Placed)
                if (part.Type.OpenDrag > 0 && IsOn(part))
                    widest = Math.Max(widest, part.Type.CanopyDiameter);
        if (widest == 0) Filled = 0;
        else if (AirDensity > 0)
            Filled = Math.Min(
                Filled + AirVelocity.Length * seconds
                    / (FillDistance * widest),
                1);
    }

    // Opór otwartych spadochronów, Cd razy pole, m².
    double OpenDrag
    {
        get
        {
            double sum = 0;
            if (Input.Switches == 0) return 0;
            foreach (PlacedPart part in Rocket.Placed)
                if (IsOn(part)) sum += part.Type.OpenDrag;
            return sum;
        }
    }

    Vector3 WantedSteer() => Input.Hold switch
    {
        _ when Landed       => default,
        Attitude.Prograde or Attitude.Retrograde
            when Heading.Length < SlowestHeading => default,
        Attitude.Prograde   => SteerTo(Heading),
        Attitude.Retrograde => SteerTo(-Heading),
        Attitude.Vertical   => SteerTo(Position),
        _                   => Input.Steer,
    };

    internal void BeforeStep(double seconds)
    {
        if (Parked) Rest();
        UsePower(seconds);
        FillChutes(seconds);
        lit = Steady;
        solid = Solid;
        Motor liquid = Rocket.Liquid;
        double steady = lit
            ? Math.Min(Rocket.Solid.Flow * seconds, solid) : 0;
        double burned = Throttled
            ? Math.Min(
                liquid.Flow * Input.Throttle * seconds, Fuel - solid)
            : 0;
        stepMass = Mass - (burned + steady) / 2;
        push = PushAxis()
            * ((burned * liquid.Exhaust + steady * Rocket.Solid.Exhaust)
                / seconds / stepMass)
            + Pushed / stepMass;
        solid -= steady;
        Fuel = Math.Max(Fuel - burned - steady, solid);
    }

    /// <summary>Ustawia zapas paliwa, stałego i ciekłego po równo.
    /// </summary>
    /// <param name="mass">Całe paliwo, kg.</param>
    internal void Refuel(double mass)
    {
        Fuel = Math.Clamp(mass, 0, Rocket.FuelMass);
        solid = Rocket.FuelMass > 0
            ? Rocket.Solid.Fuel * (Fuel / Rocket.FuelMass) : 0;
    }

    /// <summary>Odrzuca pracujący człon, jeśli jest następny.</summary>
    /// <returns>Czy coś odpadło.</returns>
    bool DropStage()
    {
        if (Rocket.Next is not { } next || Crashed) return false;
        world.Release(this);
        // Podstawa statku przesuwa się do dna tego, co zostaje.
        State.Positions[Slot] += Turning.Rotate(
            Rotation, NoseAxis * (next.Floor - Rocket.Floor));
        double share = ChargeShare;
        Rocket = next;
        Charge = share * next.Battery.Capacity;
        Dropped++;
        Fuel = next.FuelMass;
        solid = next.Solid.Fuel;
        lit = false;
        stepMass = Mass;
        Landed = false;
        return true;
    }

    /// <summary>
    /// Zamienia świeży statek w człon, który właśnie odpada od innego.
    /// </summary>
    /// <param name="ship">Statek tuż przed odrzuceniem członu.</param>
    /// <param name="number">Który to kawałek odrzucanego członu.</param>
    /// <param name="velocity">Prędkość statku przed odrzuceniem.</param>
    internal void BreakOff(Craft ship, int number, Vector3D velocity)
    {
        static double Part(double left, double full, double own) =>
            full > 0 ? own * (left / full) : 0;
        Rocket spent = ship.Rocket.Spent[number];
        piece = number;
        double charge = ship.ChargeShare;
        Rocket = spent;
        Parent = ship.Id;
        Dropped = ship.Dropped;
        solid = Part(
            ship.Solid, ship.Rocket.Solid.Fuel, spent.Solid.Fuel);
        Fuel = solid + Part(
            ship.Fuel - ship.Solid, ship.Rocket.Liquid.Fuel,
            spent.Liquid.Fuel);
        Charge = charge * spent.Battery.Capacity;
        // Nikt nim już nie steruje, więc pali tak, jak palił.
        lit = ship.lit;
        Powered = ship.Powered;
        Input = new(
            default, ship.Input.Throttle, Switches: ship.Input.Switches);
        SkinTemperature = ship.SkinTemperature;
        Rotation = ship.Rotation;
        spin = ship.spin;
        stepMass = Mass;
        // Odpychają się, więc wspólny pęd zostaje ten sam.
        double rest = ship.Rocket.Next!.DryMass + ship.Rocket.Next.FuelMass;
        double share = rest / (rest + Mass);
        // Boczne rakiety odskakują na boki, a człon zostaje w tyle.
        Vector3D kick = spent.Aside == default
            ? ship.Nose * PushOff
            : Turning.Rotate(Rotation, spent.Aside.Unit) * -PushOff;
        Place(
            ship.Reference,
            ship.Position + Turning.Rotate(
                Rotation,
                spent.Aside + NoseAxis * (spent.Floor - ship.Rocket.Floor)),
            velocity - kick * share);
        State.Velocities[ship.Slot] += kick * (1 - share);
    }

    /// <summary>Odrzuca człony, o które prosi sterowanie.</summary>
    internal void FollowStaging()
    {
        while (Dropped < Input.Stage && DropStage()) { }
    }

    internal void AfterStep(double seconds)
    {
        Warm(seconds);
        if (Parked)
        {
            FollowGround();
            return;
        }
        Strain();
        Reference = world.System.ReferenceFor(State.Positions[Slot]);
        Collide(seconds);
    }

    void Warm(double seconds)
    {
        SkinTemperature = Heating.After(
            Rocket.Look.Radius, NoseFirst, AirVelocity.Length,
            AirDensity, SkinTemperature, seconds);
        if (!Crashed && SkinTemperature > Rocket.HeatLimit)
            Damage = Damage.Heat;
    }

    // W gęstym powietrzu szybka rakieta ustawiona bokiem łamie się wpół.
    void Strain()
    {
        if (!Crashed && FeelAir(AirVelocity, Body.AirAt(Altitude)).Bending
            > Rocket.SideLimit) Damage = Damage.Stress;
    }

    /// <summary>
    /// Przyspieszenie poza grawitacją, m/s²: ciąg oraz siły powietrza liczone
    /// względem jego ruchu.
    /// </summary>
    internal Vector3D Acceleration(
        Vector3D[] positions, Vector3D[] velocities)
    {
        if (Parked) return default;
        Vector3D position = positions[Slot] - positions[Reference];
        double altitude = position.Length - Body.Radius;
        Air air = Body.AirAt(altitude);
        if (air.Density == 0) return push;

        Vector3D flow = velocities[Slot]
            - velocities[Reference]
            - Body.GroundVelocityAt(position)
            - Body.WindAt(position);
        Vector3D force =
            Turning.Rotate(Rotation, FeelAir(flow, air).Force);
        return push + force / stepMass;
    }

    internal void Write(BinaryWriter writer)
    {
        writer.Write(Id);
        writer.Write(RocketId);
        writer.Write(Dropped);
        writer.Write(Parent);
        writer.Write(piece);
        writer.Write(apart);
        writer.Write(Gimbal.X);
        writer.Write(Gimbal.Y);
        writer.Write(Filled);
        writer.Write(Fuel);
        writer.Write(solid);
        writer.Write(lit);
        writer.Write(Landed);
        writer.Write((byte)Damage);
        writer.Write(SkinTemperature);
        writer.Write(Reference);
        writer.Write(Rotation);
        writer.Write(spin);
        Input.Write(writer);
        writer.Write(Charge);
        writer.Write(Powered);
        writer.Write((byte)calm);
        writer.Write(resting);
        if (!resting) return;
        writer.Write(restSpot);
        writer.Write(restRotation);
        writer.Write((ulong)(restSwitches >> 64));
        writer.Write((ulong)restSwitches);
    }

    /// <summary>
    /// Wczytuje to, co zapisał <see cref="Write"/>, poza numerem i rakietą:
    /// te są potrzebne wcześniej, żeby statek w ogóle powstał.
    /// </summary>
    internal void Read(BinaryReader reader)
    {
        int dropped = reader.ReadInt32();
        if (dropped < 0 || dropped >= Assembly.MostStages)
            throw new InvalidDataException("zły stan statku");
        while (Dropped < dropped)
        {
            Rocket = Rocket.Next
                ?? throw new InvalidDataException("zły stan statku");
            Dropped++;
        }
        Parent = reader.ReadInt32();
        piece  = reader.ReadInt32();
        apart  = reader.ReadBoolean();
        if (Parent != 0)
            Rocket = piece >= 0 && piece < Rocket.Spent.Length
                ? Rocket.Spent[piece]
                : throw new InvalidDataException("zły stan statku");
        Vector2 swivel = new(reader.ReadSingle(), reader.ReadSingle());
        if (!(swivel.Length() <= 1.01f))
            throw new InvalidDataException("zły stan statku");
        Gimbal    = swivel;
        Filled    = reader.ReadFinite();
        if (Filled is < 0 or > 1)
            throw new InvalidDataException("zły stan statku");
        Fuel      = reader.ReadFinite();
        solid     = reader.ReadFinite();
        lit       = reader.ReadBoolean();
        if (solid < 0 || solid > Rocket.Solid.Fuel)
            throw new InvalidDataException("zły stan statku");
        Landed    = reader.ReadBoolean();
        Damage    = (Damage)reader.ReadByte();
        SkinTemperature = reader.ReadFinite();
        Reference = reader.ReadInt32();
        if (Reference < 0 || Reference >= world.System.Bodies.Length)
            throw new InvalidDataException("nieznane ciało odniesienia");
        if (!Enum.IsDefined(Damage) || !(SkinTemperature is > 0 and < 1e6)
            || Fuel < 0 || Fuel > Rocket.FuelMass)
            throw new InvalidDataException("zły stan statku");
        stepMass  = Mass;
        Rotation  = reader.ReadQuaternion();
        spin      = reader.ReadVector3();
        Input     = CraftInput.Read(reader);
        Charge    = reader.ReadFinite();
        Powered   = reader.ReadBoolean();
        calm      = reader.ReadByte();
        resting   = reader.ReadBoolean();
        if (Charge < 0 || Charge > Rocket.Battery.Capacity)
            throw new InvalidDataException("zły stan statku");
        if (!resting) return;
        restSpot     = reader.ReadVector3D();
        restRotation = reader.ReadQuaternion();
        restSwitches = new(reader.ReadUInt64(), reader.ReadUInt64());
    }
}
