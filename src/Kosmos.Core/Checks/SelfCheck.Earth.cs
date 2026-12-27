using static Kosmos.Vector3D;

namespace Kosmos;

// Prawdziwa Ziemia: teren, obrót, lot na orbitę i powrót z niej.
public static partial class SelfCheck
{
    const double DayLength = 86164.1;       // s, obrót względem gwiazd

    static void CheckEarth(Content core)
    {
        CheckHeights(core.Bodies["ziemia"]);
        CheckAir(core.Bodies["ziemia"]);
        CheckSeams(core.Bodies["ziemia"]);
        CheckMorning(core);
        CheckParking(core);
        CheckEarthLaunch(core);
        CheckReentry(core);
        CheckGlow();
    }

    static double HeightOf(Body body, double latitude, double longitude) =>
        body.GroundAt(new LaunchSite
        {
            Name = "", Latitude = latitude, Longitude = longitude,
        }.Direction);

    static void CheckHeights(Body earth)
    {
        double everest = HeightOf(earth, 27.99, 86.93);
        double warsaw = HeightOf(earth, 52.23, 21.01);
        double pacific = HeightOf(earth, 0, -140);
        Check(
            "teren zgadza się z mapą świata",
            everest is > 6000 and < 8900 && warsaw is > 70 and < 150
                && pacific == 0,
            $"Mount Everest {everest:F0} m, Warszawa {warsaw:F0} m, "
            + $"Pacyfik {pacific:F0} m");
    }

    // Ściany sześcianu muszą się stykać bez uskoków.
    // Tablice Atmosfery Wzorcowej z 1976 roku: wysokość (m), gęstość
    // (kg/m³) i prędkość dźwięku (m/s).
    static void CheckAir(Body earth)
    {
        (double Altitude, double Density, double Sound)[] table =
        [
            (0, 1.225, 340.29), (5000, 0.73643, 320.55),
            (11_000, 0.36480, 295.15), (20_000, 0.088910, 295.07),
            (40_000, 0.0039957, 317.19), (60_000, 3.0968e-4, 315.07),
            (80_000, 1.8458e-5, 282.54),
        ];
        double worst = table.Max(real =>
        {
            Air air = earth.AirAt(real.Altitude);
            return Math.Max(
                Math.Abs(air.Density / real.Density - 1),
                Math.Abs(air.SoundSpeed / real.Sound - 1));
        });
        Check(
            "powietrze zgadza się z Atmosferą Wzorcową",
            worst < 0.02 && earth.AirAt(100_000).Density is > 4e-7 and < 8e-7,
            $"do 80 km błąd najwyżej {worst * 100:F1}%, na 100 km "
            + $"{earth.AirAt(100_000).Density:E1} kg/m³");
    }

    static void CheckSeams(Body earth)
    {
        double worst = 0;
        for (int i = 0; i < 2000; i++)
        {
            double along = i / 1000.0 - 1;
            double Step(Vector3D a, Vector3D b) =>
                Math.Abs(earth.GroundAt(a) - earth.GroundAt(b));
            const double tiny = 1e-7;
            worst = Math.Max(worst, Math.Max(
                Step(new(1 + tiny, 1, along), new(1, 1 + tiny, along)),
                Step(new(along, 1 + tiny, -1), new(along, 1, -1 - tiny))));
        }
        Check(
            "ściany mapy stykają się bez uskoków",
            worst < 1,
            $"największy {worst:F2} m");
    }

    // Gra zaczyna się rano, niezależnie od długości doby.
    static void CheckMorning(Content core)
    {
        foreach (string name in (string[])["Earth", "Moon"])
        {
            var world = new World(core);
            int body = IndexOf(world.System, name);
            int star = Array.FindIndex(
                world.System.Bodies, b => b.Light != null);
            world.WaitForMorning(body, 0);
            Craft craft = world.Spawn("husarz", body);
            NBody state = world.System.State;
            double height = double.RadiansToDegrees(Portable.Asin(Dot(
                craft.Position.Unit,
                (state.Positions[star] - state.Positions[body]).Unit)));
            Check(
                $"start wypada rano: {name}",
                height is > 20 and < 30,
                $"Słońce {height:F0}° nad horyzontem po "
                + $"{world.Time / 3600:F0} h");
        }
    }

    // Rakieta na platformie obraca się razem z Ziemią, a po dobie wraca.
    static void CheckParking(Content core)
    {
        var world = new World(core) { Warp = 1000 };
        int earth = IndexOf(world.System, "Earth");
        Craft craft = world.Spawn("husarz", earth);
        Vector3D start = craft.Position, spot = LocalSpot(world, craft);
        while (world.Time < DayLength) world.Advance();
        double wandered = (LocalSpot(world, craft) - spot).Length;
        double closed = (craft.Position - start).Length;
        Check(
            "rakieta stoi na obracającej się Ziemi",
            craft.Landed && !craft.Crashed && wandered < 0.1
                && closed < 465 * 20 && Dot(craft.Nose, craft.Position.Unit)
                    > 0.9999,
            $"po dobie {wandered * 1000:F1} mm od miejsca startu");
    }

    static Vector3D LocalSpot(World world, Craft craft) =>
        craft.Body.AxesAt(world.Time).ToLocal(craft.Position);

    static void CheckEarthLaunch(Content core)
    {
        var world = new World(core);
        Craft craft =
            world.Spawn("husarz", IndexOf(world.System, "Earth"));
        double radius = craft.Body.Radius, air = craft.Body.AtmosphereTop;
        double strongest = 0, hottest = 0, loudest = 0;
        void Burn(Vector3D direction)
        {
            // Najwyżej 3 g, jak prawdziwe rakiety z załogą.
            double throttle =
                Math.Min(1, 3 * 9.81 * craft.Mass / craft.Rocket.Thrust);
            Fly(world, craft, craft.SteerTo(direction), throttle);
            strongest = Math.Max(strongest, craft.Load);
            hottest = Math.Max(hottest, craft.SkinTemperature);
            loudest = Math.Max(loudest, craft.DynamicPressure);
        }

        while (!craft.Crashed && craft.Fuel > 0
            && craft.Orbit.Apoapsis - radius < 200_000)
        {
            double progress =
                Math.Clamp((craft.Altitude - 1500) / 118_000, 0, 1);
            double pitch =
                Math.PI / 2 * (1 - Portable.Pow(progress, 0.45));
            Burn(Gentle(craft, craft.Position.Unit * Portable.Sin(pitch)
                + East(craft) * Portable.Cos(pitch)));
        }
        while (!craft.Crashed && craft.Orbit.TimeToApoapsis is > 15 and < 5000)
            Fly(world, craft, default, Steady(craft), Attitude.Prograde);
        while (!craft.Crashed && craft.Fuel > 0
            && craft.Orbit.Periapsis - radius < air + 30_000) Burn(East(craft));

        Check(
            "Husarz wchodzi na orbitę Ziemi",
            !craft.Crashed && craft.Orbit.Closed
                && craft.Orbit.Periapsis - radius > air,
            $"{(craft.Orbit.Apoapsis - radius) / 1000:F0} x "
            + $"{(craft.Orbit.Periapsis - radius) / 1000:F0} km po "
            + $"{world.Time:F0} s, zostało {craft.DeltaV:F0} m/s; najwyżej "
            + $"{strongest:F1} g, {loudest / 1000:F0} kPa i {hottest:F0} K");
    }

    // Bokiem rakieta hamuje wysoko, w rzadkim powietrzu, i przeżywa, a nosem
    // do przodu wpada szybka w gęste i płonie.
    static void CheckReentry(Content core)
    {
        var (sideways, side, sideLoad) = Reenter(core, Attitude.Vertical);
        var (noseFirst, nose, _) = Reenter(core, Attitude.Prograde);
        Check(
            "powrót z orbity bokiem",
            sideways.Damage == Damage.None && sideways.Mach < 1,
            $"najwyżej {side:F0} K i {sideLoad:F1} g, na 10 km Mach "
            + $"{sideways.Mach:F1}");
        Check(
            "powrót nosem do przodu kończy się spaleniem",
            noseFirst.Damage == Damage.Heat,
            $"rozpada się na {noseFirst.Altitude / 1000:F0} km przy "
            + $"{nose:F0} K");
    }

    // Przy powrocie z Księżyca grzeje też światło samej plazmy.
    // Prąd w śladzie ma być nieściśliwy, a żar nie może się mnożyć.
    static void CheckWake()
    {
        var wake = new WakeFlow();
        const int steps = 60;
        long start = Environment.TickCount64;
        for (int i = 0; i < steps; i++) wake.Step(aspect: 8);
        double each = (Environment.TickCount64 - start) / (double)steps;
        double leak = wake.Leak();
        (float least, float most) = wake.HeatRange;
        Check(
            "ślad reentry wiruje jak płyn",
            leak < 0.15 && least >= 0 && most is > 0.3f and <= 2,
            $"rozbieżność {leak:P1}, żar {least:F2}..{most:F2}, "
            + $"krok {each:F1} ms");
    }

    static void CheckGlow()
    {
        double Heat(double speed) => Heating.Flux(3.5, 0, speed, 3e-4, 300);
        double growth = Heat(11_000) / Heat(7800);
        double air = Portable.Pow(11_000 / 7800.0, 3);
        Check(
            "plazma grzeje światłem powyżej 9 km/s",
            growth > 1.1 * air && Heat(8999) < Heat(9001),
            $"z Księżyca {Heat(11_000) / 1e6:F1} MW/m², z orbity "
            + $"{Heat(7800) / 1e6:F1}; samo powietrze dałoby {air:F1} raza "
            + $"więcej, a jest {growth:F1}");
    }

    // Zejście z orbity bez paliwa do 10 km albo do spalenia.
    static (Craft Craft, double Hottest, double Strongest) Reenter(
        Content core, Attitude hold)
    {
        var world = new World(core);
        int earth = IndexOf(world.System, "Earth");
        Craft craft = world.Spawn("husarz", earth);
        craft.Fuel = 0;
        const double slope = 0.025;         // rad, pod horyzont
        craft.Place(
            earth,
            new(0, craft.Body.Radius + 119_000, 0),
            new(7800 * Portable.Cos(slope), -7800 * Portable.Sin(slope), 0));
        craft.Rotation = NoseEastWingsLevel();
        double hottest = 0, strongest = 0;
        while (!craft.Crashed && craft.Altitude is > 10_000 and < 200_000)
        {
            Fly(world, craft, default, 0, hold);
            hottest = Math.Max(hottest, craft.SkinTemperature);
            strongest = Math.Max(strongest, craft.Load);
        }
        return (craft, hottest, strongest);
    }
}
