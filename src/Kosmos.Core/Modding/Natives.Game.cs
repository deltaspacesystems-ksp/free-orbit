using FreeOrbit;

namespace Kosmos.Modding;

// Druga strona klasy Engine z FreeOrbit.Api: dostęp moda do świata.
static partial class Natives
{
    static IEnumerable<(string Name, Native Native)> GameFunctions()
    {
        const string E = "FreeOrbit.Engine::";
        yield return ($"{E}World/1", (machine, _, a) =>
            Value.From(Read(machine.World, (WorldNumber)a[0].Int)));
        yield return ($"{E}Notify/1", (machine, _, a) =>
        {
            machine.Screen.Notify(machine.Text(a[0].Ref));
            return default;
        });

        yield return ($"{E}ShipCount/0", (machine, _, _) =>
            Value.From(machine.World.Crafts.Count));
        yield return ($"{E}ShipAt/1", (machine, _, a) =>
            Value.From(machine.World.Crafts[a[0].Int].Id));
        yield return ($"{E}ShipExists/1", (machine, _, a) =>
            Value.From(machine.World.Find(a[0].Int) != null));
        yield return ($"{E}Rocket/1", (machine, _, a) =>
            Value.From(Ship(machine, a[0]).RocketId));
        yield return ($"{E}Ship/2", (machine, _, a) => Value.From(
            Read(Ship(machine, a[0]), (ShipNumber)a[1].Int)));
        yield return ($"{E}ShipAxis/3", (machine, _, a) => Value.From(
            Axis(Read(Ship(machine, a[0]), (ShipVector)a[1].Int), a[2].Int)));

        yield return ($"{E}SetShip/3", (machine, _, a) =>
        {
            Write(Ship(machine, a[0]), (ShipNumber)a[1].Int, a[2].Double);
            return default;
        });
        yield return ($"{E}SetSteer/4", (machine, _, a) =>
        {
            Craft craft = Ship(machine, a[0]);
            craft.Input = (craft.Input with
            {
                Steer = VectorFrom(a).ToSingle(),
            }).Sanitized();
            return default;
        });
        yield return ($"{E}Push/4", (machine, _, a) =>
        {
            Vector3D force = VectorFrom(a);
            // Nieskończoność zepsułaby cały świat, nie tylko mod.
            if (!(force.Length < MostForce))
                throw new ArgumentOutOfRangeException();
            Ship(machine, a[0]).Pushed += force;
            return default;
        });
        yield return ($"{E}Show/3", (machine, _, a) =>
        {
            machine.Screen.Show(
                Ship(machine, a[0]).Id, machine.Text(a[1].Ref),
                machine.Text(a[2].Ref));
            return default;
        });

        yield return ($"{E}BodyCount/0", (machine, _, _) =>
            Value.From(machine.World.System.Bodies.Length));
        yield return ($"{E}BodyName/1", (machine, _, a) =>
            Value.From(machine.World.System.Bodies[a[0].Int].Name));
        yield return ($"{E}Body/2", (machine, _, a) => Value.From(
            Read(machine.World, a[0].Int, (BodyNumber)a[1].Int)));
    }

    // Tysiąc razy więcej niż ciąg największej rakiety, N.
    const double MostForce = 1e12;

    static Vector3D VectorFrom(Span<Value> a) =>
        new(a[1].Double, a[2].Double, a[3].Double);

    static Craft Ship(Machine machine, Value id) =>
        machine.World.Find(id.Int) ?? throw new InvalidOperationException();

    static double Axis(Vector3D vector, int axis) => axis switch
    {
        0 => vector.X,
        1 => vector.Y,
        _ => vector.Z,
    };

    static double Read(World world, WorldNumber which) => which switch
    {
        WorldNumber.Time  => world.Time,
        WorldNumber.Step  => World.Tick * world.Warp,
        WorldNumber.Warp  => world.Warp,
        WorldNumber.Ticks => world.Ticks,
        _ => throw new ArgumentOutOfRangeException(),
    };

    static double Read(World world, int body, BodyNumber which) =>
        which switch
        {
            BodyNumber.Radius => world.System.Bodies[body].Radius,
            BodyNumber.SurfaceGravity =>
                world.System.Bodies[body].SurfaceGravity,
            BodyNumber.AtmosphereTop =>
                world.System.Bodies[body].AtmosphereTop,
            _ => Axis(
                world.System.State.Positions[..world.System.Bodies.Length]
                    [body],
                which - BodyNumber.PositionX),
        };

    static double Read(Craft craft, ShipNumber which) => which switch
    {
        ShipNumber.Fuel            => craft.Fuel,
        ShipNumber.MaxFuel         => craft.Rocket.FuelMass,
        ShipNumber.Mass            => craft.Mass,
        ShipNumber.Altitude        => craft.Altitude,
        ShipNumber.Height          => craft.Height,
        ShipNumber.SkinTemperature => craft.SkinTemperature,
        ShipNumber.HeatLimit       => craft.Rocket.HeatLimit,
        ShipNumber.Load            => craft.Load,
        ShipNumber.Mach            => craft.Mach,
        ShipNumber.AirDensity      => craft.AirDensity,
        ShipNumber.DynamicPressure => craft.DynamicPressure,
        ShipNumber.DeltaV          => craft.DeltaV,
        ShipNumber.Throttle        => craft.Input.Throttle,
        ShipNumber.Hold            => (int)craft.Input.Hold,
        ShipNumber.Body            => craft.Reference,
        ShipNumber.Landed          => craft.Landed ? 1 : 0,
        ShipNumber.Crashed         => craft.Crashed ? 1 : 0,
        ShipNumber.Burning         => craft.Burning ? 1 : 0,
        ShipNumber.InOrbit         => craft.InOrbit ? 1 : 0,
        ShipNumber.Charge          => craft.Charge,
        ShipNumber.MaxCharge       => craft.Rocket.Battery.Capacity,
        ShipNumber.Volts           => craft.Grid.Volts,
        ShipNumber.Amps            => craft.Grid.Amps,
        ShipNumber.PowerMade       => craft.Grid.Made,
        ShipNumber.PowerUsed       => craft.Grid.Used,
        ShipNumber.Powered         => craft.Powered ? 1 : 0,
        ShipNumber.Apoapsis  => craft.Orbit.Apoapsis - craft.Body.Radius,
        ShipNumber.Periapsis => craft.Orbit.Periapsis - craft.Body.Radius,
        _ => throw new ArgumentOutOfRangeException(),
    };

    static Vector3D Read(Craft craft, ShipVector which) => which switch
    {
        ShipVector.Position        => craft.Position,
        ShipVector.Velocity        => craft.Velocity,
        ShipVector.SurfaceVelocity => craft.SurfaceVelocity,
        ShipVector.AirVelocity     => craft.AirVelocity,
        ShipVector.Nose            => craft.Nose,
        ShipVector.Steer           => Vector3D.From(craft.Input.Steer),
        _ => throw new ArgumentOutOfRangeException(),
    };

    static void Write(Craft craft, ShipNumber which, double value)
    {
        switch (which)
        {
            case ShipNumber.Fuel when double.IsFinite(value):
                craft.Fuel = Math.Clamp(value, 0, craft.Rocket.FuelMass);
                break;
            case ShipNumber.Throttle:
                craft.Input =
                    (craft.Input with { Throttle = value }).Sanitized();
                break;
            case ShipNumber.Hold:
                craft.Input = (craft.Input with
                {
                    Hold = (Attitude)(byte)Math.Clamp(value, 0, 255),
                }).Sanitized();
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }
}
