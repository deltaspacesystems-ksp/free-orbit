using System.Diagnostics;
using System.Numerics;
using static Kosmos.Vector3D;

namespace Kosmos;

// Cała gra bez ekranu: start na orbitę i lot na skrzydłach.
public static partial class SelfCheck
{
    static void CheckFlight(Content core)
    {
        foreach (string rocket in core.Rockets.Keys) CheckLaunch(core, rocket);
        CheckWings(core);
        CheckStaging(core);
        CheckSolid(core);
        CheckHotStaging(core, "orlik");
        CheckHotStaging(core, "iskierka");
        CheckHotStaging(core, "husarz-ciezki");
        CheckGimbal(core);
        CheckChutes(core);
        CheckBalance(core);
        CheckTumble(core);
    }

    // Lecąc ukośnie, samolot sam wraca nosem do przodu, rakieta ze
    // statecznikami jest prawie obojętna (resztę trzyma wychylany silnik),
    // a goły kadłub się przewraca.
    static void CheckBalance(Content core)
    {
        double Righting(string rocketId, double fuel)
        {
            Rocket rocket = core.Rockets[rocketId];
            double attack = double.DegreesToRadians(4);
            Vector3D flow = new(0, Portable.Cos(attack), Portable.Sin(attack));
            // Moment wokół +X obraca nos (+Y) w stronę +Z, czyli lotu.
            return Aerodynamics.On(
                rocket, flow * 250, default, new(1.2, 1e5, 340),
                Balance.Of(rocket, fuel * rocket.FuelMass).Center).Torque.X;
        }
        double fins = Righting("pionier", 0.5);
        double wings = Righting("jaskolka", 0);
        double bare = Righting("husarz", 0.5);
        Check(
            "stateczniki prostują lot",
            fins > bare / 10 && wings > 0 && bare < 0,
            $"Pionier {fins / 1000:F0} kN·m, Jaskółka {wings / 1000:F0}, "
            + $"goły Husarz {bare / 1000:F0}");
    }

    // Rakieta rzucona bokiem w gęste powietrze ma się złamać.
    static void CheckTumble(Content core)
    {
        var world = new World(core);
        Craft craft = world.Spawn("pionier", IndexOf(world.System, "Nova"));
        craft.Place(
            craft.Reference,
            new(0, craft.Body.Radius + 2000, 0),
            new(700, 0, 0));
        double before = craft.DynamicPressure;
        for (int i = 0; i < 100 && !craft.Crashed; i++)
            Fly(world, craft, default, 0, Attitude.Vertical);
        Check(
            "bok w gęstym powietrzu łamie rakietę",
            craft.Damage == Damage.Stress,
            $"przy naporze {before / 1000:F0} kPa: {craft.Damage}");
    }

    // Prosty autopilot wchodzi na orbitę, więc gra jest do przejścia.
    static void CheckLaunch(Content core, string rocketId)
    {
        var world = new World(core);
        Craft craft = world.Spawn(rocketId, IndexOf(world.System, "Nova"));
        double radius = craft.Body.Radius, air = craft.Body.AtmosphereTop;
        double Apoapsis() => craft.Orbit.Apoapsis - radius;
        double Periapsis() => craft.Orbit.Periapsis - radius;
        // Stacja i lądownik nie są do startu z planety.
        if (craft.Rocket.Thrust < 1.2 * craft.Mass
            * craft.Body.SurfaceGravity) return;
        bool CanBurn() => !craft.Crashed
            && (craft.Fuel > 0 || craft.Rocket.Next?.Thrust > 0);
        bool Climbing() => Dot(craft.Position, craft.Velocity) > 0;

        while (CanBurn() && Apoapsis() < air + 20_000)
            Fly(world, craft, craft.SteerTo(ClimbDirection(craft)), 1);
        while (!craft.Crashed && Climbing()
            && craft.Orbit.TimeToApoapsis > 15)
            Fly(world, craft, default, Steady(craft), Attitude.Prograde);
        while (CanBurn() && Periapsis() < air + 5_000)
            Fly(world, craft, craft.SteerTo(East(craft)), 1);

        Check(
            $"{craft.Rocket.Name} wchodzi na orbitę",
            !craft.Crashed && craft.Orbit.Closed && Periapsis() > air,
            $"{Apoapsis() / 1000:F0} x {Periapsis() / 1000:F0} km "
            + $"po {world.Time:F0} s, zostało {craft.DeltaV:F0} m/s"
            + (craft.Crashed ? $", {craft.Damage}" : ""));
    }

    static Vector3D East(Craft craft) => craft.Body.EastAt(craft.Position);

    // Pionowo do 1 km, potem coraz bardziej na wschód; poziomo na 45 km.
    static Vector3D ClimbDirection(Craft craft)
    {
        double progress =
            Math.Clamp((craft.Altitude - 1000) / 44_000, 0, 1);
        double pitch = Math.PI / 2 * (1 - Math.Sqrt(progress));
        return Gentle(craft, craft.Position.Unit * Portable.Sin(pitch)
            + East(craft) * Portable.Cos(pitch));
    }

    // Bez ciągu nie działają dysze, a same silniczki nie utrzymają rakiety
    // prosto w powietrzu.
    static double Steady(Craft craft) => craft.DynamicPressure > 20
        ? Math.Clamp(craft.DynamicPressure / 5000, 0.1, 0.4) : 0;

    // W gęstym powietrzu nos trzyma się blisko kierunku lotu, jak u
    // prawdziwych rakiet, bo dysze nie przemogłyby naporu z boku.
    static Vector3D Gentle(Craft craft, Vector3D wanted)
    {
        // Pa·rad; ze statecznikami można śmielej.
        double safe = craft.Rocket.Surfaces.Length > 0 ? 5000 : 3000;
        double most = safe / Math.Max(craft.DynamicPressure, 1);
        Vector3D ahead = craft.AirVelocity.Unit;
        Vector3D aside = wanted.Unit - ahead;
        return most > 1 || aside.Length < most ? wanted
            : ahead + aside.Unit * most;
    }

    // Człon po odrzuceniu ma lecieć dalej sam, a pęd i masa nie znikają.
    static void CheckStaging(Content core)
    {
        var world = new World(core);
        Craft craft = world.Spawn(
            "orlik", IndexOf(world.System, "Earth"));
        Vector3D up = craft.Position.Unit;
        craft.Place(
            craft.Reference, up * (craft.Body.Radius + 300_000),
            craft.Body.EastAt(up) * 7000);
        double mass = craft.Mass;
        Vector3D before = craft.Velocity * mass;
        world.Apply(craft.Id, new(default, 0, Stage: 1));
        world.Advance();
        Craft spent = world.Crafts.Single(other => other.Parent == craft.Id);
        Vector3D after =
            craft.Velocity * craft.Mass + spent.Velocity * spent.Mass;
        double together = craft.Mass + spent.Mass;
        for (int i = 0; i < 500; i++) world.Advance();
        double away = (craft.Position - spent.Position).Length;
        byte[] saved = world.Save();
        Check(
            "odrzucony człon leci dalej sam",
            Math.Abs(together - mass) < 1
                // Jeden takt grawitacji to 0,2 m/s.
                && (after - before).Length / mass < 0.3
                && !craft.Crashed && !spent.Crashed && away is > 20 and < 80
                && World.Load(core, saved).Save().AsSpan()
                    .SequenceEqual(saved),
            $"{spent.Mass:F0} kg, po 10 s {away:F0} m za statkiem");

        world.Remove(craft.Id);
        Check(
            "człony znikają razem ze swoim statkiem",
            world.Crafts.Count == 0, $"zostało {world.Crafts.Count}");
    }

    // Paliwo stałe raz zapalone pali się pełnym ciągiem do końca.
    static void CheckSolid(Content core)
    {
        var world = new World(core);
        Craft craft = world.Spawn(
            "iskierka", IndexOf(world.System, "Earth"));
        Vector3D up = craft.Position.Unit;
        craft.Place(
            craft.Reference, up * (craft.Body.Radius + 400_000),
            craft.Body.EastAt(up) * 7600);
        Motor motor = craft.Rocket.Solid;
        double liquid = craft.Fuel - craft.Solid;
        world.Advance();
        bool cold = !craft.Burning;
        Fly(world, craft, default, 0.01);
        double spent = liquid - (craft.Fuel - craft.Solid);
        Fly(world, craft, default, 0);
        bool steady = craft.ThrustNow == motor.Thrust;
        byte[] saved = world.Save();
        bool same = World.Load(core, saved).Save().AsSpan()
            .SequenceEqual(saved);
        int ticks = 2;
        for (; craft.Burning && ticks < 10_000; ticks++)
            Fly(world, craft, default, 0);
        double expected = motor.Fuel / motor.Flow;
        Check(
            "paliwo stałe pali się do końca bez ciągu",
            cold && steady && same && !craft.Crashed && spent > 0
                && Math.Abs(ticks * World.Tick - expected) < 0.1
                && Math.Abs(craft.Fuel - (liquid - spent)) < 1e-6,
            $"{ticks * World.Tick:F1} s, wzór {expected:F1} s");

        Rocket rocket = core.Rockets["iskierka"].Source!;
        Rocket weak = Assembly.Build(
            rocket with
            {
                Parts =
                [
                    .. rocket.Parts.Select(part =>
                        part.Part == "rakieta-stala-mala"
                            ? part with { Limit = 0.5 } : part),
                ],
            },
            core.Parts);
        Check(
            "ograniczenie ciągu wydłuża palenie",
            Math.Abs(weak.Solid.Flow * 2 / motor.Flow - 1) < 1e-9
                && weak.Solid.Fuel == motor.Fuel,
            $"{weak.Solid.Fuel / weak.Solid.Flow:F1} s");
    }

    // Człon odrzucony pod pełnym ciągiem pali się dalej, a statek ma to
    // przeżyć.
    static void CheckHotStaging(Content core, string rocketId)
    {
        var world = new World(core);
        Craft craft = world.Spawn(
            rocketId, IndexOf(world.System, "Earth"));
        Vector3D up = craft.Position.Unit;
        craft.Place(
            craft.Reference, up * (craft.Body.Radius + 300_000),
            craft.Body.EastAt(up) * 7000);
        for (int i = 0; i < 50; i++) Fly(world, craft, default, 1);
        world.Apply(craft.Id, new(default, 1, Stage: 1));
        world.Advance();
        Craft spent = world.Crafts.First(other => other.Parent == craft.Id);
        double fuel = spent.Fuel;
        bool burning = spent.Burning;
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < 1000; i++) world.Advance();
        double cost = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Check(
            $"{craft.Rocket.Name}: odrzucony człon pali się dalej",
            burning && spent.Fuel < fuel && !craft.Crashed,
            $"po 20 s {spent.Fuel / fuel:P0} paliwa, "
                + $"{(craft.Position - spent.Position).Length:F0} m od "
                + $"statku, statek {craft.Damage}, człon {spent.Damage}, "
                + $"{cost / 1000:F2} ms na takt");
    }

    // Kapsuła na spadochronach ma osiąść cało, a tkanina zostać w całości.
    static void CheckChutes(Content core)
    {
        var world = new World(core);
        Craft craft = world.Spawn(
            "orlik", IndexOf(world.System, "Earth"));
        world.Apply(craft.Id, new(default, 0, Stage: 3));
        world.Advance();
        Vector3D up = craft.Position.Unit;
        craft.Place(
            craft.Reference, up * (craft.Body.Radius + 1500),
            craft.Body.GroundVelocityAt(craft.Position)
                + craft.Body.EastAt(up) * 80);
        PlacedPart pack = craft.Rocket.Placed.Single(
            part => part.Type.OpenDrag > 0);
        CraftInput open =
            new CraftInput(default, 0, Stage: 3).Toggle(pack.Number);
        var chutes = new Chutes();
        double hardest = 0, falling = 0;
        for (int i = 0; i < 20_000 && craft.Flying; i++)
        {
            if (craft.Height > 5)
                falling = Dot(craft.SurfaceVelocity, craft.Position.Unit);
            world.Apply(craft.Id, open);
            world.Advance();
            chutes.Update(world, (float)World.Tick);
            hardest = Math.Max(hardest, craft.Load);
        }
        byte[]? cloth = chutes.VerticesOf(craft, pack, out _);
        float highest = cloth == null ? 0 : Enumerable
            .Range(0, cloth.Length / Model.VertexSize)
            .Max(n => System.Runtime.InteropServices.MemoryMarshal
                .Read<Vector3>(cloth.AsSpan(n * Model.VertexSize)).Length());
        Check(
            "kapsuła siada cało na spadochronach z tkaniny",
            craft is { Landed: true, Crashed: false }
                && highest is > 20 and < 60 && hardest < 8,
            $"{craft.Mass:F0} kg, dotyka przy {-falling:F1} m/s, "
                + $"szarpnięcie {hardest:F1} g, tkanina do {highest:F0} m");
    }

    // Pod ciągiem rakietą kręcą dysze: wychylają się i wracają.
    static void CheckGimbal(Content core)
    {
        var world = new World(core);
        Craft craft = world.Spawn(
            "husarz", IndexOf(world.System, "Earth"));
        Vector3D up = craft.Position.Unit;
        craft.Place(
            craft.Reference, up * (craft.Body.Radius + 300_000), default);
        double most = 0, fastest = 0;
        void Hold(Vector3 steer, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                Vector3D nose = craft.Nose;
                Fly(world, craft, steer, 1);
                most = Math.Max(most, craft.Gimbal.Length());
                fastest = Math.Max(
                    fastest, (craft.Nose - nose).Length / World.Tick);
            }
        }
        Hold(new(1, 0, 0), 200);
        Hold(default, 300);
        Check(
            "rakietę obracają wychylane dysze, spokojnie i do zera",
            most is > 0.5 and <= 1.01 && fastest is > 0.1 and < 0.3
                && craft.Gimbal.Length() < 0.05,
            $"najwyżej {double.RadiansToDegrees(fastest):F0}°/s, "
                + $"wychylenie {100 * most:F0}%, na koniec "
                + $"{100 * craft.Gimbal.Length():F1}%");
    }

    // Skrzydła mają nieść dalej niż goły kadłub, a zbyt duży kąt natarcia ma
    // przeciągać.
    static void CheckWings(Content core)
    {
        double hull = Glide(core, "pionier", attackDegrees: 6);
        double wings = Glide(core, "jaskolka", attackDegrees: 6);
        double held = LiftToDrag(core, "jaskolka", attackDegrees: 6);
        double stalled = LiftToDrag(core, "jaskolka", attackDegrees: 35);
        Check(
            "skrzydła niosą",
            wings > 1.5 * hull && wings > 4,
            $"{wings:F1} m lotu na 1 m wysokości, bez skrzydeł {hull:F1} m");
        Check(
            "przeciągnięcie psuje lot",
            stalled < held / 2,
            $"przy 35° siła nośna to {stalled:F1} oporu, przy 6° "
                + $"{held:F1}");
    }

    // Ile razy siła nośna jest większa od oporu przy 150 m/s nad ziemią.
    static double LiftToDrag(
        Content core, string rocketId, double attackDegrees)
    {
        var world = new World(core);
        Craft craft = world.Spawn(rocketId, IndexOf(world.System, "Nova"));
        double attack = double.DegreesToRadians(attackDegrees);
        Vector3D ahead = new(0, Portable.Cos(attack), Portable.Sin(attack));
        Vector3D force = Aerodynamics.On(
            craft.Rocket, ahead * 150, default, craft.Body.AirAt(0),
            craft.Rocket.Look.Length / 2).Force;
        double drag = -Dot(force, ahead);
        return (force + ahead * drag).Length / drag;
    }

    // Lot bez silnika ze stałym kątem natarcia. Zwraca, ile metrów w poziomie
    // daje metr wysokości.
    static double Glide(Content core, string rocketId, double attackDegrees)
    {
        const double startAltitude = 5000;
        var world = new World(core);
        Craft craft = world.Spawn(rocketId, IndexOf(world.System, "Nova"));
        double radius = craft.Body.Radius;
        craft.Fuel = 0;
        craft.Place(
            craft.Reference,
            new(0, radius + startAltitude, 0),
            new(150, 0, 0));
        craft.Rotation = NoseEastWingsLevel();

        double attack = double.DegreesToRadians(attackDegrees);
        // Do pierwszego dotknięcia, bo potem już tylko szoruje po ziemi.
        while (craft.Height > craft.Rocket.Look.Length && !craft.Crashed)
        {
            Vector3D ahead = craft.Velocity.Unit, up = craft.Position.Unit;
            Vector3D lift = (up - ahead * Dot(up, ahead)).Unit;
            Vector3D nose =
                ahead * Portable.Cos(attack) + lift * Portable.Sin(attack);
            Fly(world, craft, craft.SteerTo(nose), 0);
        }
        double angle = Portable.Atan2(craft.Position.X, craft.Position.Y);
        return angle * radius / startAltitude;
    }

    static Quaternion NoseEastWingsLevel()
    {
        const float quarter = MathF.PI / 2;
        return Quaternion.CreateFromAxisAngle(-Vector3.UnitZ, quarter)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitY, quarter);
    }
}
