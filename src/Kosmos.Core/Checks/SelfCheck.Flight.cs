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
        CheckBalance(core);
        CheckTumble(core);
    }

    // Lecąc ukośnie, rakieta ze statecznikami sama wraca nosem do przodu,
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
            fins > 0 && wings > 0 && bare < 0,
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
            Fly(world, craft, default, 0, Attitude.Prograde);
        while (CanBurn() && Periapsis() < air + 5_000)
            Fly(world, craft, craft.SteerTo(East(craft)), 1);

        Check(
            $"{craft.Rocket.Name} wchodzi na orbitę",
            !craft.Crashed && craft.Orbit.Closed && Periapsis() > air,
            $"{Apoapsis() / 1000:F0} x {Periapsis() / 1000:F0} km "
            + $"po {world.Time:F0} s, zostało {craft.DeltaV:F0} m/s");
    }

    static Vector3D East(Craft craft) => craft.Body.EastAt(craft.Position);

    // Pionowo do 1 km, potem coraz bardziej na wschód; poziomo na 45 km.
    static Vector3D ClimbDirection(Craft craft)
    {
        double progress =
            Math.Clamp((craft.Altitude - 1000) / 44_000, 0, 1);
        double pitch = Math.PI / 2 * (1 - Math.Sqrt(progress));
        return craft.Position.Unit * Portable.Sin(pitch)
            + East(craft) * Portable.Cos(pitch);
    }

    // Skrzydła mają nieść dalej niż goły kadłub, a zbyt duży kąt natarcia ma
    // przeciągać.
    static void CheckWings(Content core)
    {
        double hull = Glide(core, "pionier", attackDegrees: 6);
        double wings = Glide(core, "jaskolka", attackDegrees: 6);
        double stalled = Glide(core, "jaskolka", attackDegrees: 35);
        Check(
            "skrzydła niosą",
            wings > 2 * hull && wings > 4,
            $"{wings:F1} m lotu na 1 m wysokości, bez skrzydeł {hull:F1} m");
        Check(
            "przeciągnięcie psuje lot",
            stalled < wings / 2,
            $"przy 35° tylko {stalled:F1} m");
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
