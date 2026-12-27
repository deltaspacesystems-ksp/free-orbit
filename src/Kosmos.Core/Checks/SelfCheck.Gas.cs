namespace Kosmos;

// Planety gazowe, start z orbity i burze pyłowe.
public static partial class SelfCheck
{
    static void CheckGas(Content core)
    {
        CheckOrbitStart(core);
        CheckCrush(core);
        CheckDustStorms(core);
    }

    static void CheckOrbitStart(Content core)
    {
        var world = new World(core);
        int jupiter = IndexOf(world.System, "Jupiter");
        Craft craft = world.Spawn("iskra", jupiter);
        double wanted = craft.Body.LaunchSites[0].Orbit;
        for (int i = 0; i < 100; i++) Fly(world, craft, default, 0);
        double low  = craft.Orbit.Periapsis - craft.Body.Radius;
        double high = craft.Orbit.Apoapsis - craft.Body.Radius;
        Check(
            "start z orbity Jowisza",
            !craft.Crashed && !craft.Landed
                && low > 0.95 * wanted && high < 1.05 * wanted,
            $"{low / 1000:F0} x {high / 1000:F0} km");
    }

    static void CheckCrush(Content core)
    {
        var world = new World(core);
        Craft craft = world.Spawn(
            "iskra", IndexOf(world.System, "Jupiter"));
        Body body = craft.Body;
        void PutAt(double altitude)
        {
            Vector3D place =
                craft.Position.Unit * (body.Radius + altitude);
            craft.Place(
                craft.Reference, place, body.GroundVelocityAt(place));
        }

        PutAt(-10_000);
        Fly(world, craft, default, 0, Attitude.Vertical);
        bool falling = !craft.Crashed && !craft.Landed;
        PutAt(body.Gas!.Floor + 1);
        for (int i = 0; i < 100 && !craft.Crashed; i++)
            Fly(world, craft, default, 0, Attitude.Vertical);
        Check(
            "Jowisz nie ma gruntu, a w głębi zgniata statek",
            falling && craft.Damage == Damage.Pressure,
            $"na -10 km {(falling ? "spada dalej" : "stoi")}, "
                + $"na {body.Gas.Floor / 1000:F0} km: {craft.Damage}");
    }

    static void CheckDustStorms(Content core)
    {
        Body mars = core.Bodies["mars"];
        DustStorms storms = mars.Atmosphere!.Dust!.Storms!;
        const int years = 350;
        int counted = Enumerable.Range(0, years).Count(year =>
            storms.At((year + storms.Season) * storms.Year + 30 * 86400)
                > 0.9f);
        double every = (double)years / Math.Max(counted, 1);
        float calm = storms.At(storms.Season * storms.Year - 86400);
        Check(
            "burze pyłowe na Marsie zdarzają się co kilka lat",
            Math.Abs(every - storms.Every) < 1 && calm < 0.01f,
            $"raz na {every:F1} lat marsjańskich");
    }
}
