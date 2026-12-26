namespace Kosmos;

// Prąd ma się zgadzać z prawem Ohma i z prawdziwymi urządzeniami.
public static partial class SelfCheck
{
    static void CheckPower(Content core)
    {
        CheckBattery();
        CheckPanels(core);
        CheckEmpty(core);
        CheckIon(core);
    }

    static void CheckBattery()
    {
        // 10 kWh przy 28,8 V, jak część "bateria".
        var battery = new Battery(36e6, 28.8);
        double amps = battery.Current(0.5, 1000);
        double volts = battery.OpenVolts(0.5) - amps * battery.Ohms;
        Check(
            "moc to napięcie razy prąd",
            Math.Abs(volts * amps - 1000) < 1e-6
                && volts < battery.OpenVolts(0.5)
                && battery.Current(0.5, -1000) < 0,
            $"1000 W = {volts:F2} V × {amps:F1} A, "
            + $"opór {battery.Ohms * 1000:F1} mΩ");
    }

    static Craft InOrbit(
        Content core, string rocket, int dropped, double height,
        out World world)
    {
        world = new World(core);
        int earth = IndexOf(world.System, "Ziemia");
        Craft craft = world.Spawn(rocket, earth);
        double radius = craft.Body.Radius + height;
        Vector3D up = craft.Position.Unit;
        craft.Place(
            earth, up * radius,
            East(craft) * Math.Sqrt(craft.Body.Mu / radius));
        world.Apply(craft.Id, new(
            default, 0, Stage: (byte)dropped, Switches: UInt128.MaxValue));
        world.Advance();
        return craft;
    }

    // Stacja z panelami ma przetrwać noc na baterii i naładować się w dzień.
    static void CheckPanels(Content core)
    {
        Craft craft = InOrbit(core, "zorza", 0, 4e5, out World world);
        double most = 0, least = 1, dark = 0, light = 0;
        double end = world.Time + 5600;
        world.Warp = 50;
        while (world.Time < end)
        {
            world.Advance();
            Vector3D sun = Sunlight.At(
                world.System, world.System.State.Positions[craft.Slot]);
            if (sun.Length < 0.01) dark += World.Tick * world.Warp;
            else light += World.Tick * world.Warp;
            most = Math.Max(most, craft.Grid.Made);
            least = Math.Min(least, craft.ChargeShare);
        }
        double night = dark / (dark + light);
        Check(
            "stacja żyje z paneli",
            craft.Powered && night is > 0.2 and < 0.42
                && most is > 5_000 and < 50_000 && least < 1,
            $"noc przez {night * 100:F0}% orbity, do {most / 1000:F1} kW, "
            + $"akumulator najniżej {least * 100:F0}%");
    }

    static void CheckEmpty(Content core)
    {
        Craft craft = InOrbit(core, "orlik", 3, 4e5, out World world);
        world.Warp = 1000;
        double start = world.Time;
        while (craft.Powered && world.Time - start < 1e5) world.Advance();
        double hours = (world.Time - start) / 3600;
        world.Warp = 1;
        craft.Fuel = craft.Rocket.FuelMass;
        var before = craft.Rotation;
        for (int i = 0; i < 50; i++)
            Fly(world, craft, System.Numerics.Vector3.One, 1);
        Check(
            "bez prądu kapsuła milknie",
            !craft.Powered && !craft.Burning && hours is > 5 and < 8
                && craft.Rotation == before,
            $"10 kWh starcza na {hours:F1} h");
    }

    // Prawdziwy silnik jonowy: 0,236 N z 6,9 kW, więc działa latami.
    static void CheckIon(Content core)
    {
        Craft craft = InOrbit(core, "zwiadowca", 2, 2e7, out World world);
        world.Warp = 1000;
        double before = craft.Velocity.Length, fuel = craft.Fuel;
        double start = world.Time;
        world.Apply(craft.Id, craft.Input with { Throttle = 1 });
        while (world.Time - start < 86_400) world.Advance();
        double burnt = fuel - craft.Fuel;
        double gained = craft.Rocket.ExhaustVelocity
            * Portable.Log((craft.Mass + burnt) / craft.Mass);
        Check(
            "silnik jonowy pcha przy przyspieszonym czasie",
            craft.Powered && craft.Burning && world.Warp == 1000
                && gained is > 1 and < 100,
            $"{gained:F1} m/s na dobę, {burnt * 1000:F0} g ksenonu, "
            + $"{craft.Grid.Used:F0} W przy {craft.Grid.Volts:F1} V");
    }
}
