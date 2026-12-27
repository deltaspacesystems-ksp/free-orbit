using System.Numerics;
using static Kosmos.Vector3D;

namespace Kosmos;

// Czym statek się obraca: tylko tym, co naprawdę ma. Dysze silników i płaty
// robią to razem, a czego nie zdołają, dokładają koła reakcyjne i silniczki.
public sealed partial class Craft
{
    const double TurnRate = 0.25;           // rad/s przy pełnym sterze
    const double FastestRoll = 1.6;         // rad/s, dla samolotów
    const double TurnResponse = 5;          // 1/s, jak szybko łapie obrót
    const double AutopilotGain = 2.5;       // pełny ster od 0.4 rad błędu

    // Siłowniki: jak szybko gonią cel i ile pełnych wychyleń na sekundę
    // najwyżej zdążą. Dysza robi około 15°/s, a lotka 60°/s.
    const double ActuatorResponse = 12, NozzleSpeed = 3, FlapSpeed = 3;

    // Słabszy moment niż taki (w rad/s² razy bezwładność) nie jest wart
    // machania płatami ani hydrazyny.
    const double Worthwhile = 0.01;

    // Bez opływu płaty ustawia się tak, jakby leciał nosem do przodu.
    const double SlowestFlow = 8;           // m/s

    static readonly Air Still = new(1.2, 1e5, 340);

    Vector3D nozzles;       // X i Z wspólne, Y skręcenie w koło
    Vector3D flaps;         // na osiach statku, -1 do 1
    Vector3D stored;        // obrót kół reakcyjnych w osiach świata, N·m·s
    Vector3D jetPush;       // N, w układzie statku, na ten takt
    double steering;        // jak mocno pracują silniczki i koła, 0 do 1
    double[] bent = [];     // wychylenia Rocket.Surfaces; NaN = złożony

    /// <summary>Największe momenty na osiach statku, N·m.</summary>
    /// <param name="Nozzles">Dysz; X i Z ujemne, gdy są nad środkiem masy.
    /// </param>
    /// <param name="Flaps">Płatów.</param>
    /// <param name="Wheels">Kół reakcyjnych.</param>
    /// <param name="Jets">Silniczków.</param>
    readonly record struct Authority(
        Vector3D Nozzles, Vector3D Flaps, Vector3D Wheels, Vector3D Jets)
    {
        /// <summary>Dysze i płaty razem.</summary>
        public Vector3D Main => new(
            Math.Abs(Nozzles.X) + Flaps.X, Nozzles.Y + Flaps.Y,
            Math.Abs(Nozzles.Z) + Flaps.Z);

        public Vector3D Total => Main + Wheels + Jets;
    }

    /// <summary>Wychylenie dysz, od -1 do 1: X w stronę lokalnego +X, Y
    /// w stronę +Z.</summary>
    public Vector2 Gimbal => new((float)nozzles.X, (float)nozzles.Z);

    /// <summary>Hydrazyna do silniczków, kg.</summary>
    public double Monopropellant { get; internal set; }

    double MonopropellantShare => Rocket.Monopropellant > 0
        ? Monopropellant / Rocket.Monopropellant : 0;

    /// <summary>
    /// Ukos dysz tego silnika w układzie statku: przesunięcie na X i Z na
    /// metr wysokości, a Twist to samo w koło na metr od osi silnika.
    /// </summary>
    internal (Vector2 Lean, float Twist) SwivelOf(PlacedPart engine)
    {
        PartType type = engine.Type;
        if (type.Thrust == 0 || !IsFiring(type)) return default;
        bool single = type.Nozzles.Length == 1;
        Vector3D lean = new Nozzle(
            single ? From(engine.Place) : default, 0, 0).Leaning(
                single ? nozzles : nozzles with { Y = 0 }) * type.GimbalSine;
        double widest = single ? 0 : type.Nozzles.Max(at =>
            Math.Sqrt(at[0] * at[0] + at[2] * at[2]));
        return (
            new((float)lean.X, (float)lean.Z),
            widest > 0
                ? (float)(nozzles.Y * type.GimbalSine / widest) : 0);
    }

    /// <summary>Wychylenie płata, rad; zero u innych części.</summary>
    internal double BendOf(PlacedPart part)
    {
        for (int i = 0; i < bent.Length && i < Rocket.Surfaces.Length; i++)
            if (Rocket.Surfaces[i].Part.Number == part.Number)
                return double.IsNaN(bent[i]) ? 0 : bent[i]
                    * double.DegreesToRadians(part.Type.Deflection);
        return 0;
    }

    // Po odrzuceniu członu płaty są już inne.
    double[] Bent => bent.Length == Rocket.Surfaces.Length ? bent : [];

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
        axis = axis.Unit;
        // Szybciej niż da się wyhamować na pozostałym kącie nie wolno, bo
        // ciężka rakieta przeleciałaby za cel.
        Balance balance = Balance;
        Vector3D most = AuthorityNow(balance, out _).Total;
        double brake = (Math.Abs(axis.X) * most.X + Math.Abs(axis.Z) * most.Z)
            / balance.Pitch;
        double steer = Math.Min(
            angle * AutopilotGain, Math.Sqrt(brake * angle) / TurnRate);
        return (axis * Math.Min(steer, 1)).ToSingle();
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

    // Ciąg dyszy w tej chwili, N.
    double ThrustOf(in Nozzle nozzle) => nozzle.Engine switch
    {
        { Solid: true }                => Steady ? nozzle.Thrust : 0,
        _ when !Throttled              => 0,
        { TopMach: > 0 } engine        =>
            nozzle.Thrust * Input.Throttle * Breath(engine),
        _                              => nozzle.Thrust * Input.Throttle,
    };

    Authority AuthorityNow(in Balance balance, out Vector3D[] turned)
    {
        double center = balance.Center, lean = 0, roll = 0;
        foreach (Nozzle nozzle in Rocket.Nozzles)
        {
            double side = ThrustOf(nozzle) * nozzle.Sine;
            lean += side * (center - nozzle.Place.Y);
            roll += side * Nozzle.AwayFromAxis(nozzle.Place);
        }
        Vector3D aside = default;
        if (Powered && Monopropellant > 0)
            foreach (JetBlock block in Rocket.Jets)
            {
                Vector3D arm = block.Place - NoseAxis * center;
                aside += new Vector3D(
                    Cross(arm, block.Force(new(1, 0, 0), center)).X,
                    Cross(arm, block.Force(new(0, 1, 0), center)).Y,
                    Cross(arm, block.Force(new(0, 0, 1), center)).Z);
            }
        double wheels = Powered ? Rocket.Wheels.Torque : 0;
        turned = TurnedByFlaps(center);
        return new(
            new(lean, roll, lean), PowerOf(turned),
            new(wheels, wheels, wheels), aside);
    }

    static Vector3D Absolute(Vector3D v) =>
        new(Math.Abs(v.X), Math.Abs(v.Y), Math.Abs(v.Z));

    // Moment, jaki daje pełne wychylenie każdego płata, N·m.
    Vector3D[] TurnedByFlaps(double center)
    {
        AirSurface[] surfaces = Rocket.Surfaces;
        if (surfaces.Length == 0) return [];
        Vector3D flow = Turning.RotateBack(Rotation, AirVelocity);
        Air air = Body.AirAt(Altitude);
        bool slow = Landed && flow.Length < SlowestFlow;
        if (air.Density == 0) return new Vector3D[surfaces.Length];
        return
        [
            .. surfaces.Select(surface =>
                surface.Reach == 0 || IsFolded(surface.Part) ? default
                : slow
                    ? Aerodynamics.Turned(
                        surface, NoseAxis * SlowestFlow, default, Still,
                        center)
                    : Aerodynamics.Turned(
                        surface, flow, From(spin), air, center)),
        ];
    }

    bool IsFolded(PlacedPart part) =>
        part.Type.OpenModel != null && !IsOn(part);

    // Najlepszy płat na każdej osi.
    static Vector3D BestOf(Vector3D[] turned) =>
        turned.Aggregate(default(Vector3D), (most, one) =>
        {
            one = Absolute(one);
            return new(
                Math.Max(most.X, one.X), Math.Max(most.Y, one.Y),
                Math.Max(most.Z, one.Z));
        });

    // Moment wszystkich płatów przy pełnym sterze. Słabszy płat wychyla się
    // tylko w części, patrz BendFlaps, więc suma największych byłaby za duża.
    static Vector3D PowerOf(Vector3D[] turned)
    {
        static double Power(double own, double most) =>
            most > 0 ? own * own / most : 0;
        Vector3D best = BestOf(turned);
        return turned.Aggregate(default(Vector3D), (sum, one) => sum
            + new Vector3D(
                Power(one.X, best.X), Power(one.Y, best.Y),
                Power(one.Z, best.Z)));
    }

    // Każdy płat skręca się na tyle, na ile pomaga w zadanym obrocie: lotki
    // na końcach skrzydeł przeciwnie, a ster wysokości na ogonie razem.
    void BendFlaps(Vector3D[] turned)
    {
        Vector3D best = BestOf(turned);
        static double Part(double own, double most) =>
            most > 0 ? own / most : 0;
        if (bent.Length != turned.Length) bent = new double[turned.Length];
        for (int i = 0; i < turned.Length; i++)
            bent[i] = IsFolded(Rocket.Surfaces[i].Part) ? double.NaN
                : Math.Clamp(
                    flaps.X * Part(turned[i].X, best.X)
                        + flaps.Y * Part(turned[i].Y, best.Y)
                        + flaps.Z * Part(turned[i].Z, best.Z),
                    -1, 1);
    }

    static Vector3D Moved(
        Vector3D now, Vector3D wanted, double speed, double seconds)
    {
        Vector3D way = (wanted - now)
            * (1 - Portable.Exp(-ActuatorResponse * seconds));
        double far = way.Length, most = speed * seconds;
        return now + (far > most ? way * (most / far) : way);
    }

    static Vector3D Within(Vector3D v, Vector3D most) => new(
        Math.Clamp(v.X, -most.X, most.X), Math.Clamp(v.Y, -most.Y, most.Y),
        Math.Clamp(v.Z, -most.Z, most.Z));

    static Vector3D PartOf(Vector3D wanted, Vector3D most) => Within(
        new(
            most.X > 0 ? wanted.X / most.X : 0,
            most.Y > 0 ? wanted.Y / most.Y : 0,
            most.Z > 0 ? wanted.Z / most.Z : 0),
        new(1, 1, 1));

    // Stabilizator: rozdziela między urządzenia moment, który doprowadza
    // obrót do zadanego i odpiera powietrze. Zwraca moment wszystkiego poza
    // płatami, bo te czuje powietrze.
    Vector3D SteeringTorque(
        in Balance balance, Vector3D turning, double seconds)
    {
        Authority most = AuthorityNow(balance, out Vector3D[] turned);
        Vector3D inertia = new(balance.Pitch, balance.Roll, balance.Pitch);
        // Samolot ma lotki daleko od osi, więc przechyla się szybciej.
        double rolling = Math.Clamp(
            most.Main.Y / balance.Roll / 2, TurnRate, FastestRoll);
        Vector3 steer = WantedSteer();
        double response = (1 - Portable.Exp(-TurnResponse * seconds)) / seconds;
        Vector3D lacking = (new Vector3D(
            steer.X * TurnRate, steer.Y * rolling, steer.Z * TurnRate)
                - turning) * response;
        BendStraight();
        Vector3D wanted = new Vector3D(
            lacking.X * inertia.X, lacking.Y * inertia.Y,
            lacking.Z * inertia.Z)
                - FeelAir(AirVelocity, Body.AirAt(Altitude)).Torque;
        // Kół stabilizator nie czuje, a to one trzymają nos przy pasie,
        // więc na ziemi drążek wychyla ster wysokości wprost.
        if (steer.X != 0 && IsOnWheels())
            wanted += new Vector3D(steer.X * most.Main.X, 0, 0);

        Vector3D main = most.Main, spare = inertia * Worthwhile;
        Vector3D part = PartOf(wanted, main + spare);
        nozzles = Moved(
            nozzles,
            new(
                part.Z * Math.Sign(most.Nozzles.Z),
                part.Y * Math.Sign(most.Nozzles.Y),
                -part.X * Math.Sign(most.Nozzles.X)),
            NozzleSpeed, seconds);
        // Bez opływu płaty stoją prosto, zamiast machać na próżno.
        static double Useful(double flap, double small) =>
            flap / (flap + small);
        flaps = Moved(
            flaps,
            new(
                part.X * Useful(most.Flaps.X, spare.X),
                part.Y * Useful(most.Flaps.Y, spare.Y),
                part.Z * Useful(most.Flaps.Z, spare.Z)),
            FlapSpeed, seconds);
        BendFlaps(turned);

        Vector3D left = wanted - Within(wanted, main);
        Vector3D wheels = SpinWheels(left, seconds);
        return NozzleTorque(balance.Center) + wheels
            + FireJets(
                left - wheels, spare, most.Jets, balance.Center, seconds);
    }

    void BendStraight()
    {
        if (bent.Length != Rocket.Surfaces.Length)
            bent = new double[Rocket.Surfaces.Length];
        for (int i = 0; i < bent.Length; i++)
            bent[i] = IsFolded(Rocket.Surfaces[i].Part) ? double.NaN : 0;
    }

    // shortcut: silnik z boku nie skręca rakiety samym ciągiem, bo środek
    // masy liczy się zawsze w osi; doliczyć razem z nim.
    Vector3D NozzleTorque(double center)
    {
        Vector3D sum = default;
        foreach (Nozzle nozzle in Rocket.Nozzles)
            sum += Cross(
                nozzle.Place - NoseAxis * center,
                nozzle.Leaning(nozzles)
                    * (nozzle.Sine * ThrustOf(nozzle)));
        return sum;
    }

    // Koła oddają statkowi obrót, który same przejmują, aż się nasycą.
    Vector3D SpinWheels(Vector3D wanted, double seconds)
    {
        (double torque, double momentum) = Rocket.Wheels;
        if (torque == 0 || !Powered) return default;
        Vector3D most = new(torque, torque, torque);
        Vector3D given = Within(wanted, most);
        Vector3D after = stored
            - Turning.Rotate(Rotation, given) * seconds;
        if (after.Length > momentum && after.Length > stored.Length)
            return default;
        stored = after;
        steering = Math.Max(steering, given.Length / torque);
        return given;
    }

    Vector3D FireJets(
        Vector3D wanted, Vector3D small, Vector3D most, double center,
        double seconds)
    {
        if (most == default || wanted.Length < small.Length
            && Input.Steer == default) return default;
        Vector3D part = PartOf(wanted, most), torque = default;
        double spent = 0;
        foreach (JetBlock block in Rocket.Jets)
        {
            Vector3D force = block.Force(part, center);
            jetPush += force;
            torque += Cross(block.Place - NoseAxis * center, force);
            spent += (Math.Abs(force.Y) + (force with { Y = 0 }).Length)
                / block.Exhaust * seconds;
        }
        steering = Math.Max(steering, part.Length);
        Monopropellant = Math.Max(Monopropellant - spent, 0);
        return torque;
    }

    // Kierunek ciągu przy obecnym wychyleniu dysz.
    Vector3D PushAxis()
    {
        Vector3D sum = default;
        foreach (Nozzle nozzle in Rocket.Nozzles)
            sum += nozzle.Push(nozzles) * ThrustOf(nozzle);
        double thrust = ThrustNow;
        return Turning.Rotate(
            Rotation, thrust > 0 ? sum / thrust : NoseAxis);
    }

    // Na postoju stery ruszają się za drążkiem, żeby było widać, że działają.
    void ShowControls(double seconds)
    {
        Vector3D stick = From(Input.Steer);
        if (Rocket.Surfaces.Length == 0
            || stick == default && flaps == default && bent.Length > 0)
            return;
        flaps = Moved(flaps, stick, FlapSpeed, seconds);
        if (stick == default && flaps.Length < 1e-3) flaps = default;
        BendFlaps(TurnedByFlaps(Balance.Center));
    }

    /// <summary>
    /// Obraca statek wokół środka masy: momentami powietrza i sterów, a po
    /// zniszczeniu samego powietrza.
    /// </summary>
    internal void Turn(double seconds)
    {
        (steering, jetPush) = (0, default);
        WakeIfNeeded();
        if (Landed)
        {
            spin = default;
            nozzles = default;
            if (!Crashed) ShowControls(seconds);
            return;
        }
        Balance balance = Balance;
        Vector3D turning = From(spin), torque = default;
        if (!Crashed && Powered && Parent == 0)
            torque = SteeringTorque(balance, turning, seconds);
        else
            BendStraight();
        torque += FeelAir(AirVelocity, Body.AirAt(Altitude)).Torque;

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

    void ReadSteering(BinaryReader reader)
    {
        nozzles = reader.ReadVector3D();
        flaps   = reader.ReadVector3D();
        stored  = reader.ReadVector3D();
        Monopropellant = reader.ReadFinite();
        if (!(nozzles.Length <= 2 && flaps.Length <= 2)
            || Monopropellant < 0
            || Monopropellant > Rocket.Monopropellant)
            throw new InvalidDataException("bad craft state");
    }
}
