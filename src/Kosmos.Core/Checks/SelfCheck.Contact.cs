using System.Numerics;
using static Kosmos.Vector3D;

namespace Kosmos;

// Statek ma stać, przewracać się i rozbijać o to, co widać.
public static partial class SelfCheck
{
    static void CheckContact(Content core)
    {
        CheckPads(core);
        CheckStanding(core);
        CheckToppling(core);
        CheckBuildings(core);
        CheckRocks(core);
        CheckShips(core);
    }

    // Żadna rakieta nie może startować z wnętrza wieży.
    static void CheckPads(Content core)
    {
        var world = new World(core);
        var stuck = new List<string>();
        int count = 0;
        for (int body = 0; body < world.System.Bodies.Length; body++)
            for (int site = 0;
                site < world.System.Bodies[body].LaunchSites.Length; site++)
            {
                if (world.System.Bodies[body].LaunchSites[site].Orbit > 0)
                    continue;
                foreach (string rocket in core.Rockets.Keys)
                {
                    Craft craft = world.Spawn(rocket, body, site);
                    count++;
                    stuck.AddRange(craft.TouchedSolids().Select(solid =>
                        $"{rocket} na {world.System.Bodies[body]
                            .LaunchSites[site].Name}: {solid}"));
                    world.Remove(craft.Id);
                }
            }
        Check(
            "platformy są wolne",
            stuck.Count == 0,
            $"{count} ustawień; {string.Join("; ", stuck)}");
    }

    static Craft DropOnMoon(
        Content core, string rocket, double height, double lean,
        out World world)
    {
        world = new World(core);
        Craft craft = world.Spawn(rocket, IndexOf(world.System, "Księżyc"));
        Vector3D up = craft.Position.Unit, east = East(craft);
        craft.Place(
            craft.Reference, craft.Position + up * height,
            craft.Body.GroundVelocityAt(craft.Position));
        craft.Rotation = Turning.Swing(
            craft.Rotation, up,
            up * Portable.Cos(lean) + east * Portable.Sin(lean));
        return craft;
    }

    static double Tilt(Craft craft) => double.RadiansToDegrees(
        Portable.Acos(Math.Min(Dot(craft.Nose, craft.Position.Unit), 1)));

    static void CheckStanding(Content core)
    {
        Craft craft = DropOnMoon(core, "kos", 3, 0.1, out World world);
        for (int i = 0; i < 1500 && !craft.Landed; i++) world.Advance();
        Vector3D spot = LocalSpot(world, craft);
        double tilt = Tilt(craft);
        for (int i = 0; i < 500; i++) world.Advance();
        double wandered = (LocalSpot(world, craft) - spot).Length;
        Check(
            "lądownik staje na nogach",
            craft.Landed && !craft.Crashed && tilt < 8 && wandered < 0.001,
            $"przechył {tilt:F1}°, {world.Ticks * World.Tick:F0} s, "
            + $"drgnął o {wandered * 1000:F2} mm");
    }

    // Ze zbyt dużym przechyłem nie wraca do pionu, tylko się kładzie.
    static void CheckToppling(Content core)
    {
        Craft craft = DropOnMoon(core, "iskra", 0.5, 0.6, out World world);
        // Bez steru, bo stabilizator utrzymałby ją na dyszy.
        craft.Powered = false;
        for (int i = 0; i < 6000 && !craft.Landed && !craft.Crashed; i++)
            world.Advance();
        Check(
            "przechylona rakieta się przewraca",
            Tilt(craft) > 60,
            $"leży pod kątem {Tilt(craft):F0}°"
            + (craft.Crashed ? " i jest rozbita" : ""));
    }

    static void CheckBuildings(Content core)
    {
        var world = new World(core);
        int earth = IndexOf(world.System, "Ziemia");
        Craft craft = world.Spawn("iskra", earth);
        Body body = craft.Body;
        StandingBuilding hall = new SiteGround(core)
            .BuildingsOf(body, body.LaunchSites[0])
            .First(building => building.Model == "hala-montazowa");
        Vector3D Above(double height) => body.AxesAt(world.Time)
            .ToWorld(hall.Place + hall.Up * height);
        void Throw(double height, Vector3D way, double speed)
        {
            Vector3D place = Above(height);
            craft.Place(
                earth, place, body.GroundVelocityAt(place) + way * speed);
            craft.Rotation =
                Turning.Swing(craft.Rotation, craft.Nose, place.Unit);
        }
        const double roof = 104;        // m; maszty sięgają wyżej
        Throw(roof + 2, default, 0);
        for (int i = 0; i < 1500 && !craft.Landed && !craft.Crashed; i++)
            world.Advance();
        double height = craft.Height;
        Check(
            "na dachu hali da się stanąć",
            craft.Landed && !craft.Crashed && height is > 80 and < 115,
            $"{height:F1} m nad gruntem");

        // Tak szybko, że w jednym takcie przeleciałaby przez ścianę.
        Vector3D side = Cross(Above(0).Unit, body.NorthPole).Unit;
        Throw(50, side, 0);
        craft.Place(
            earth, craft.Position - side * 400,
            body.GroundVelocityAt(craft.Position) + side * 300);
        craft.Rotation = Turning.Swing(craft.Rotation, craft.Nose, side);
        for (int i = 0; i < 150 && !craft.Crashed; i++) world.Advance();
        double before = Dot(Above(0) - craft.Position, side);
        Check(
            "ściana zatrzymuje pędzącą rakietę",
            craft.Damage == Damage.Impact && before is > 20 and < 120,
            $"{before:F0} m przed środkiem hali");
    }

    static void CheckRocks(Content core)
    {
        var world = new World(core);
        Craft craft =
            world.Spawn("iskra", IndexOf(world.System, "Księżyc"));
        Body body = craft.Body;
        // Kilometr od platformy, gdzie nikt nie sprzątał.
        Vector3D wild = (body.LaunchSites[0].Direction * body.Radius
            + new Vector3D(300, 0, 900)).Unit;
        wild *= body.Radius + body.TerrainAt(wild);
        Obstacles.Solid[] rocks =
        [
            .. world.Obstacles.Near(body, wild, 120)
                .OrderByDescending(rock => rock.Scale),
        ];
        double Drop(Vector3D local)
        {
            Vector3D way = body.AxesAt(world.Time).ToWorld(local).Unit;
            Vector3D place =
                way * (body.Radius + body.TerrainAt(local) + 12);
            craft.Place(
                craft.Reference, place, body.GroundVelocityAt(place));
            craft.Rotation =
                Turning.Swing(craft.Rotation, craft.Nose, way);
            for (int i = 0; i < 400; i++)
            {
                world.Advance();
                if (craft.SurfaceVelocity.Length < 2 && i > 60) break;
            }
            return craft.Height;
        }
        double height = rocks.Length > 0 ? Drop(rocks[0].Place) : 0;
        Check(
            "głaz podpiera rakietę",
            rocks.Length > 0 && height > 0.3 * rocks[0].Scale,
            $"{rocks.Length} głazów w promieniu 120 m, największy "
            + $"{(rocks.Length > 0 ? rocks[0].Scale : 0):F1} m, "
            + $"rakieta {height:F1} m nad gruntem");
    }

    // Dwa statki na orbicie: pęd zostaje, a wolne zderzenie nie niszczy.
    static void CheckShips(Content core)
    {
        double Bump(double speed, out Craft first, out Craft second,
            out double apart)
        {
            var world = new World(core);
            int body = IndexOf(world.System, "Księżyc");
            first = world.Spawn("iskra", body);
            second = world.Spawn("pionier", body);
            Vector3D place = first.Position.Unit * (first.Body.Radius + 1e6);
            Vector3D side = East(first);
            first.Place(body, place, default);
            second.Place(body, place + side * 6, side * -speed);
            second.Rotation = first.Rotation;
            Vector3D Momentum(Craft a, Craft b) =>
                a.Velocity * a.Mass + b.Velocity * b.Mass;
            double before = Dot(Momentum(first, second), side);
            for (int i = 0; i < 400; i++) world.Advance();
            apart = (first.Position - second.Position).Length;
            return Math.Abs(Dot(Momentum(first, second), side) / before - 1);
        }
        double lost = Bump(2, out Craft one, out Craft two, out double apart);
        Check(
            "statki odbijają się od siebie",
            !one.Crashed && !two.Crashed && lost < 0.01
                && Dot(one.Velocity - two.Velocity, two.Position
                    - one.Position) < 1 && apart > 1.4,
            $"pęd zmienił się o {lost * 100:F2}%, dalej {apart:F1} m");
        Bump(30, out one, out two, out _);
        Check(
            "szybkie zderzenie niszczy oba",
            one.Damage == Damage.Impact && two.Damage == Damage.Impact,
            "30 m/s");
    }
}
