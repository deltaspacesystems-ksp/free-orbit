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
    // Największe przyspieszenie od spadochronu, m/s².
    const double ChuteLoad = 45;

    static readonly Vector3D NoseAxis = new(0, 1, 0);

    const double TurnRate = 0.8;            // rad/s przy pełnym sterze
    const double TurnResponse = 5;          // 1/s, jak szybko łapie obrót
    const double FastestSpin = 20;          // rad/s, dalej by się rozpadł

    // Silniczki rozpędzają obrót pustej rakiety o tyle rad/s w sekundę,
    // a pełną, cięższą, wolniej. Dysza przechyla się o ok. 5 stopni.
    const double ThrusterTurn = 1, GimbalSine = 0.087;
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

    internal Craft(World world, int index, int id, string rocketId)
    {
        this.world = world;
        Index = index;
        Id = id;
        RocketId = rocketId;
        Rocket = world.Content.Rockets[rocketId];
        Fuel = Rocket.FuelMass;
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

    /// <summary>Ile członów już odrzucono.</summary>
    public int Dropped { get; private set; }

    /// <summary>
    /// Czy część jest przełączona ze stanu początkowego, na przykład
    /// rozłożony panel.
    /// </summary>
    public bool IsOn(PlacedPart part) => Input.Switched(part.Number);

    /// <summary>Ostatnio ustawione sterowanie.</summary>
    public CraftInput Input { get; internal set; }

    /// <summary>Obrót z układu statku do świata.</summary>
    public Quaternion Rotation { get; internal set; } = Quaternion.Identity;

    /// <summary>Paliwo, kg.</summary>
    public double Fuel { get; internal set; }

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
        Rocket.ExhaustVelocity * Portable.Log(Mass / Rocket.DryMass);

    /// <summary>Czy silnik pracuje.</summary>
    public bool Burning => 
        Input.Throttle > 0 && Fuel > 0 && !Crashed && Powered;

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
        && Rocket.Thrust * Input.Throttle > GentlePush * Mass;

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
        double brake = SteeringLimit(balance).X / balance.Pitch;
        double steer = Math.Min(
            angle * AutopilotGain, Math.Sqrt(brake * angle) / TurnRate);
        return (axis.Unit * Math.Min(steer, 1)).ToSingle();
    }

    Balance Balance => Balance.Of(Rocket, Fuel);

    // Największe momenty sterowania na osiach statku, N·m: silniczki,
    // przechylana dysza i klapy w powietrzu.
    // shortcut: siły silniczków, dyszy i klap nie spychają statku w bok;
    // doliczyć, gdy dojdą części.
    Vector3D SteeringLimit(in Balance balance)
    {
        Balance empty = Balance.Of(Rocket, 0);
        double flaps = DynamicPressure
            * Aerodynamics.FlapVolume(Rocket, balance.Center);
        double gimbal = Burning
            ? Rocket.Thrust * Input.Throttle * GimbalSine * balance.Center
            : 0;
        double pitch = ThrusterTurn * empty.Pitch + gimbal + flaps;
        // Klapy są blisko osi, więc wokół niej dają mniejszy moment.
        double roll = ThrusterTurn * empty.Roll
            + flaps * Rocket.Look.Radius / Rocket.Look.Length;
        return new(pitch, roll, pitch);
    }

    // Stabilizator: moment, który doprowadza obrót do zadanego i odpiera
    // powietrze, ale nie większy, niż mają stery.
    Vector3D SteeringTorque(
        in Balance balance, Vector3D turning, Vector3D air, double seconds)
    {
        double response = (1 - Portable.Exp(-TurnResponse * seconds)) / seconds;
        Vector3D lacking =
            (From(WantedSteer()) * TurnRate - turning) * response;
        Vector3D limit = SteeringLimit(balance);
        steering = Math.Min(
            (lacking.X * lacking.X + lacking.Z * lacking.Z)
                * balance.Pitch * balance.Pitch / (limit.X * limit.X), 1);
        return new(
            Math.Clamp(
                lacking.X * balance.Pitch - air.X, -limit.X, limit.X),
            Math.Clamp(
                lacking.Y * balance.Roll - air.Y, -limit.Y, limit.Y),
            Math.Clamp(
                lacking.Z * balance.Pitch - air.Z, -limit.Z, limit.Z));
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
            return;
        }
        Balance balance = Balance;
        Vector3D turning = From(spin);
        Vector3D torque = FeelAir(AirVelocity, Body.AirAt(Altitude)).Torque;
        if (!Crashed && Powered)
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
        // Czasza rozwija się stopniami, więc szarpie nie mocniej niż tyle.
        double pull = Math.Min(
            0.5 * air.Density * there.Length * drag,
            ChuteLoad * Mass / Math.Max(there.Length, 1));
        return hull.With(there * -pull, arm);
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
        Attitude.Prograde   => SteerTo(Heading),
        Attitude.Retrograde => SteerTo(-Heading),
        Attitude.Vertical   => SteerTo(Position),
        _                   => Input.Steer,
    };

    internal void BeforeStep(double seconds)
    {
        if (Parked) Rest();
        UsePower(seconds);
        double burned = Burning ? Math.Min(FuelFlow * seconds, Fuel) : 0;
        stepMass = Mass - burned / 2;
        push = Nose
            * (burned * Rocket.ExhaustVelocity / seconds / stepMass)
            + Pushed / stepMass;
        Fuel -= burned;
    }

    /// <summary>Odrzuca pracujący człon, jeśli jest następny.</summary>
    /// <returns>Czy coś odpadło.</returns>
    bool DropStage()
    {
        if (Rocket.Next is not { } next || Crashed) return false;
        // Podstawa statku przesuwa się do dna tego, co zostaje.
        State.Positions[Slot] += Turning.Rotate(
            Rotation, NoseAxis * (next.Floor - Rocket.Floor));
        double share = ChargeShare;
        Rocket = next;
        Charge = share * next.Battery.Capacity;
        Dropped++;
        Fuel = next.FuelMass;
        stepMass = Mass;
        Landed = false;
        return true;
    }

    /// <summary>Odrzuca człony, o które prosi sterowanie.</summary>
    internal void FollowStaging()
    {
        while (Dropped < Input.Stage && DropStage()) { }
    }

    // kg/s
    double FuelFlow =>
        Rocket.Thrust / Rocket.ExhaustVelocity * Input.Throttle;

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
        writer.Write(Fuel);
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
        Fuel      = reader.ReadFinite();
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
