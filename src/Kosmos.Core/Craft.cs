using System.Numerics;
using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Co zniszczyło statek.</summary>
public enum Damage : byte
{
    /// <summary>Nic, jest cały.</summary>
    None,

    /// <summary>Uderzenie w grunt.</summary>
    Impact,

    /// <summary>Przegrzanie w powietrzu.</summary>
    Heat,
}

/// <summary>
/// Jeden statek. Położenie i prędkość podaje względem ciała odniesienia. Nos
/// to lokalne +Y, a skrzydła leżą w płaszczyźnie XY.
/// </summary>
public sealed class Craft
{
    /// <summary>Największa prędkość bezpiecznego lądowania, m/s.</summary>
    public const double SafeTouchdown = 12;

    // Cosinus przechyłu, przy którym statek jeszcze się nie przewraca.
    const double SafeTilt = 0.9;

    static readonly Vector3D NoseAxis = new(0, 1, 0);
    static readonly Vector3D WingNormal = new(0, 0, 1);

    const double TurnRate = 0.8;            // rad/s przy pełnym sterze
    const double TurnResponse = 5;          // 1/s, jak szybko łapie obrót
    const double AutopilotGain = 2.5;       // pełny ster od 0.4 rad błędu
    const double PrecisionFloor = 2000;     // m, dolna granica nad gruntem
    const double ShortestCoast = 0.5;       // s
    const double StandardGravity = 9.80665; // m/s²

    readonly World world;

    // Ustalane przed krokiem i stałe w jego trakcie.
    Vector3D push;
    Vector3D parkedSpot;                    // w układzie ciała
    double stepMass;
    Vector3 spin;

    internal Craft(World world, int index, int id, string rocketId)
    {
        this.world = world;
        Index = index;
        Id = id;
        RocketId = rocketId;
        Rocket = world.Content.Rockets[rocketId];
        Fuel = Rocket.FuelMass;
        stepMass = Mass;
    }

    /// <summary>Stały numer statku w tym świecie.</summary>
    public int Id { get; }

    /// <summary>Nazwa pliku rakiety bez ".json".</summary>
    public string RocketId { get; }

    /// <summary>Dane rakiety z pliku.</summary>
    public Rocket Rocket { get; }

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
        AirDensity > 0 ? AirVelocity.Length / Body.SoundSpeed : 0;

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
        Rocket.ExhaustVelocity * Math.Log(Mass / Rocket.DryMass);

    /// <summary>Czy silnik pracuje.</summary>
    public bool Burning => Input.Throttle > 0 && Fuel > 0 && !Crashed;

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

    // Stoi na ciele i porusza się razem z nim.
    bool Parked => Landed && !Burning;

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
        !Parked && (Burning || NearGround);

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
        double angle = Math.Atan2(axis.Length, target.Y);
        return (axis.Unit * Math.Min(angle * AutopilotGain, 1)).ToSingle();
    }

    // shortcut: obrót to stabilizator o stałej szybkości, bez momentów sił;
    // zmienić, gdy dojdą części i stery.
    internal void Turn(double seconds)
    {
        if (Crashed) return;
        double memory = Math.Exp(-TurnResponse * seconds);
        Vector3D wanted = From(WantedSteer()) * TurnRate;
        Vector3D turned = wanted * (1 - memory) + From(spin) * memory;
        spin = turned.ToSingle();
        double speed = turned.Length;
        if (speed < 1e-6) return;
        Rotation = Turning.Turn(Rotation, turned / speed, speed * seconds);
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
        parkedSpot = Axes.ToLocal(Position);
        double burned = Burning ? Math.Min(FuelFlow * seconds, Fuel) : 0;
        stepMass = Mass - burned / 2;
        push = Nose
            * (burned * Rocket.ExhaustVelocity / seconds / stepMass);
        Fuel -= burned;
    }

    // kg/s
    double FuelFlow =>
        Rocket.Thrust / Rocket.ExhaustVelocity * Input.Throttle;

    internal void AfterStep(double seconds)
    {
        Warm(seconds);
        if (Parked)
        {
            StandOnGround(Axes.ToWorld(parkedSpot).Unit);
            return;
        }
        Reference = world.System.ReferenceFor(State.Positions[Slot]);
        bool stoodBefore = Landed;
        Landed = Height <= 0;
        if (Landed) TouchGround(stoodBefore);
    }

    void Warm(double seconds)
    {
        SkinTemperature = Heating.After(
            Rocket.Look.Radius, NoseFirst, AirVelocity.Length,
            AirDensity, SkinTemperature, seconds);
        if (!Crashed && SkinTemperature > Rocket.HeatLimit)
            Damage = Damage.Heat;
    }

    void TouchGround(bool stoodBefore)
    {
        Vector3D up = Position.Unit;
        bool broken = SurfaceVelocity.Length > SafeTouchdown
            || Dot(up, Nose) < SafeTilt;
        if (broken && !Crashed) Damage = Damage.Impact;
        StandOnGround(up);
        if (!stoodBefore) world.RaiseTouchdown(this);
    }

    // shortcut: statek zawsze stoi pionowo, także na zboczu; zmienić, gdy
    // dojdzie podwozie.
    void StandOnGround(Vector3D up)
    {
        double ground = Body.GroundAt(Axes.ToLocal(up));
        Vector3D position = up * (Body.Radius + ground);
        State.Positions[Slot] = State.Positions[Reference] + position;
        State.Velocities[Slot] = State.Velocities[Reference]
            + Body.GroundVelocityAt(position);
        if (!Crashed) Rotation = Turning.Swing(Rotation, Nose, up);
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
        double density = Body.AirDensity(altitude);
        if (density == 0) return push;

        Vector3D flow = velocities[Slot]
            - velocities[Reference]
            - Body.GroundVelocityAt(position)
            - Body.WindAt(position);
        Vector3D force = Aerodynamics.Force(
            Rocket, flow, density, flow.Length / Body.SoundSpeed,
            Nose, ToWorld(WingNormal));
        return push + force / stepMass;
    }

    internal void Write(BinaryWriter writer)
    {
        writer.Write(Id);
        writer.Write(RocketId);
        writer.Write(Fuel);
        writer.Write(Landed);
        writer.Write((byte)Damage);
        writer.Write(SkinTemperature);
        writer.Write(Reference);
        writer.Write(Rotation);
        writer.Write(spin);
        Input.Write(writer);
    }

    /// <summary>
    /// Wczytuje to, co zapisał <see cref="Write"/>, poza numerem i rakietą:
    /// te są potrzebne wcześniej, żeby statek w ogóle powstał.
    /// </summary>
    internal void Read(BinaryReader reader)
    {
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
    }
}
