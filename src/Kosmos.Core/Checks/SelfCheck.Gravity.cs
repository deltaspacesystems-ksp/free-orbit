using static Kosmos.Vector3D;

namespace Kosmos;

// Fizyka porównana ze wzorami, a gdzie ich nie ma, z zasadami zachowania.
public static partial class SelfCheck
{
    // Jedno ciało: wynik całkowania musi się zgadzać ze wzorami Keplera
    // i Ciołkowskiego.
    static void CheckSingleBody(Content core)
    {
        Body nova = core.Bodies["nova"] with { Orbit = null };
        Content alone = core.With(new() { ["nova"] = nova });
        CheckCircularOrbit(alone, nova);
        CheckEllipticOrbit(alone, nova);
        CheckRocketEquation(alone);
        CheckTouchdown(alone, nova, dropFrom: 2, survives: true);
        CheckTouchdown(alone, nova, dropFrom: 1000, survives: false);
    }

    static (World World, Craft Craft) StartAt(
        Content content, Vector3D position, Vector3D velocity, int warp = 1)
    {
        var world = new World(content) { Warp = warp };
        Craft craft = world.Spawn("pionier", body: 0);
        craft.Place(0, position, velocity);
        return (world, craft);
    }

    static void CheckCircularOrbit(Content alone, Body nova)
    {
        double radius = nova.Radius + 100_000;
        double speed = Math.Sqrt(nova.Mu / radius);
        var (world, craft) =
            StartAt(alone, new(radius, 0, 0), new(0, speed, 0), warp: 100);
        double period = craft.Orbit.Period, worst = 0;
        while (world.Time < 10 * period)
        {
            world.Advance();
            double error = Math.Abs(craft.Position.Length - radius);
            worst = Math.Max(worst, error);
        }
        Check(
            "orbita kołowa trzyma wysokość",
            worst < 1,
            $"odchyłka {worst:E1} m po 10 okrążeniach");
    }

    static void CheckEllipticOrbit(Content alone, Body nova)
    {
        var (world, craft) = StartAt(
            alone,
            new(nova.Radius + 100_000, 0, 0),
            new(300, 3000, 200),
            warp: 50);
        Orbit formula = craft.Orbit;
        double lowest = double.MaxValue, highest = 0, highestAt = 0;
        while (world.Time < formula.Period)
        {
            world.Advance();
            double distance = craft.Position.Length;
            lowest = Math.Min(lowest, distance);
            if (distance <= highest) continue;
            highest = distance;
            highestAt = world.Time;
        }

        double apoapsisError = highest - formula.Apoapsis;
        double periapsisError = lowest - formula.Periapsis;
        Check(
            "apocentrum i perycentrum",
            Math.Abs(apoapsisError) < 5 && Math.Abs(periapsisError) < 5,
            $"różnica {apoapsisError:F2} / {periapsisError:F2} m");
        Check(
            "czas do apocentrum",
            Math.Abs(highestAt - formula.TimeToApoapsis) < 3,
            $"{highestAt:F0} s, wzór {formula.TimeToApoapsis:F0} s");
    }

    static void CheckRocketEquation(Content alone)
    {
        // Tak daleko, że grawitacja nic nie zmienia.
        var (world, craft) = StartAt(alone, new(1e12, 0, 0), default);
        double formula = craft.DeltaV;
        while (craft.Fuel > 0) Fly(world, craft, default, throttle: 1);
        double speed = craft.Velocity.Length;
        Check(
            "wzór Ciołkowskiego",
            Math.Abs(speed / formula - 1) < 1e-3,
            $"{speed:F0} m/s, wzór {formula:F0} m/s");
    }

    static void CheckTouchdown(
        Content alone, Body nova, double dropFrom, bool survives)
    {
        var (world, craft) =
            StartAt(alone, new(0, nova.Radius + dropFrom, 0), default);
        int touchdowns = 0;
        world.Touchdown += _ => touchdowns++;
        while (!craft.Landed) world.Advance();
        Check(
            survives ? "miękkie lądowanie" : "twarde lądowanie rozbija",
            craft.Crashed != survives && touchdowns == 1,
            $"z {dropFrom} m");
    }

    // To, czego nie umie model ze strefami wpływu.
    static void CheckManyBodies(Content core)
    {
        CheckEnergy(core);
        CheckLagrangePoint(core);
        CheckPrediction(core);
    }

    static void CheckEnergy(Content core)
    {
        const double day = 86400;
        var system = new StarSystem(core.Bodies);
        NBody state = system.State;
        int nova = IndexOf(system, "Nova"), moon = IndexOf(system, "Skała");
        double energyBefore = state.Energy();
        double nearest = double.MaxValue, farthest = 0;
        while (state.Time < 100 * day)
        {
            state.Step(state.SafeStep());
            double distance =
                (state.Positions[moon] - state.Positions[nova]).Length;
            nearest = Math.Min(nearest, distance);
            farthest = Math.Max(farthest, distance);
        }

        double change = Math.Abs(state.Energy() / energyBefore - 1);
        Check(
            "energia układu po 100 dniach",
            change < 1e-9,
            $"względna zmiana {change:E1}");
        Check(
            "księżyc nie ucieka",
            nearest > 1.4e7 && farthest < 1.6e7,
            $"{nearest / 1000:F0} do {farthest / 1000:F0} km");
    }

    // L4 to trzeci wierzchołek trójkąta równobocznego. Jest stabilny tylko
    // wtedy, gdy oba ciała ciągną statek naraz.
    static void CheckLagrangePoint(Content core)
    {
        const double moonPeriod = 145_000;
        var world = new World(core) { Warp = 5000 };
        int nova = IndexOf(world.System, "Nova");
        int moon = IndexOf(world.System, "Skała");
        Craft craft = world.Spawn("pionier", nova);
        NBody state = world.System.State;

        Vector3D MoonPosition() =>
            state.Positions[moon] - state.Positions[nova];
        Vector3D moonVelocity =
            state.Velocities[moon] - state.Velocities[nova];
        Vector3D axis = Cross(MoonPosition(), moonVelocity).Unit;
        Vector3D Turned60(Vector3D v) =>
            v * 0.5 + Cross(axis, v) * (Math.Sqrt(3) / 2);

        double moonDistance = MoonPosition().Length;
        craft.Place(nova, Turned60(MoonPosition()), Turned60(moonVelocity));
        double drift = 0;
        while (state.Time < 10 * moonPeriod)
        {
            world.Advance();
            Vector3D position =
                state.Positions[craft.Slot] - state.Positions[nova];
            double error = (position - Turned60(MoonPosition())).Length;
            drift = Math.Max(drift, error / moonDistance);
        }
        Check(
            "statek zostaje w punkcie L4",
            drift < 0.3,
            $"najdalej {drift:P0} odległości księżyca przez 10 jego obiegów");
    }

    // Prognoza toru to ta sama fizyka co lot.
    static void CheckPrediction(Content core)
    {
        var world = new World(core) { Warp = 50 };
        int nova = IndexOf(world.System, "Nova");
        Craft craft = world.Spawn("pionier", nova);
        craft.Place(nova, new(0, 2e6, 0), new(2300, 0, 0));
        var path = new Trajectory(world.System);
        path.Predict(craft);

        Vector3D predicted = path.Points[
            path.Marks.Find(mark => mark.Kind == MarkKind.Apoapsis).Point];
        double miss = double.MaxValue, period = craft.Orbit.Period;
        while (world.Time < period)
        {
            world.Advance();
            miss = Math.Min(miss, (craft.Position - predicted).Length);
        }
        Check(
            "prognoza toru zgadza się z lotem",
            miss < 2000,
            $"{miss:F0} m od przewidzianego apocentrum "
            + $"na {predicted.Length / 1000:F0} km");
    }
}
