using System.Security.Cryptography;

namespace Kosmos;

// Fundament gry w sieci: te same wejścia dają co do bitu ten sam świat,
// a migawka go wiernie odtwarza.
public static partial class SelfCheck
{
    const int HalfFlight = 1500;        // takty

    // Zmienia się tylko razem z fizyką albo układem zapisu. Gdy różni się
    // na jednym systemie, gracze nie zobaczą tego samego świata.
    const string WorldFingerprint = "B12890FD39CFAE7D";

    static void CheckNetwork(Content core)
    {
        // Bez skrótu plików modów, żeby odcisk zależał tylko od fizyki.
        core = core.With(core.Bodies);
        World world = TwoCrafts(core), twin = TwoCrafts(core);
        FlyTicks(world, 0, HalfFlight);
        FlyTicks(twin, 0, HalfFlight);
        byte[] snapshot = world.Save();
        // Odcisk pozwala porównać przebieg między komputerami i wersjami.
        string fingerprint =
            Convert.ToHexString(SHA256.HashData(snapshot))[..16];
        Check(
            "ten sam przebieg daje ten sam świat",
            snapshot.AsSpan().SequenceEqual(twin.Save())
                && fingerprint == WorldFingerprint,
            $"2 statki, {HalfFlight} taktów, "
            + $"migawka {snapshot.Length} B, odcisk {fingerprint}");

        World copy = World.Load(core, snapshot);
        FlyTicks(world, HalfFlight, 2 * HalfFlight);
        FlyTicks(copy, HalfFlight, 2 * HalfFlight);
        Check(
            "migawka odtwarza świat",
            world.Save().AsSpan().SequenceEqual(copy.Save()),
            $"zgodne co do bitu po kolejnych {HalfFlight} taktach");

        Craft first = world.Crafts[0], second = world.Crafts[1];
        Check(
            "statki lecą niezależnie",
            first.Body.Name == "Nova" && first.Altitude > 1000
                && second.Body.Name == "Skała" && second.Altitude > 1000,
            $"{first.Altitude / 1000:F1} km nad Novą, "
            + $"{second.Altitude / 1000:F1} km nad Skałą");

        Check(
            "złe dane z sieci są odrzucane",
            SanitizesInput(world) && RejectsCutSnapshots(core, snapshot),
            "NaN, zakresy, nieznany statek, ucięta migawka");
    }

    static World TwoCrafts(Content core)
    {
        var world = new World(core);
        world.Spawn("pionier", IndexOf(world.System, "Nova"));
        world.Spawn("iskra", IndexOf(world.System, "Skała"));
        return world;
    }

    static void FlyTicks(World world, int from, int to)
    {
        for (int tick = from; tick < to; tick++)
        {
            float yaw = tick is > 300 and < 340 ? -1 : 0;
            double throttle = tick < 400 ? 0.7 : 0;
            world.Apply(1, new(new(0, 0, yaw), 1));
            world.Apply(2, new(default, throttle, Attitude.Vertical));
            world.Advance();
        }
    }

    static bool SanitizesInput(World world)
    {
        const int noSuchCraft = 77;
        var garbage = new CraftInput(
            new(float.NaN, 9, -9),
            double.PositiveInfinity,
            (Attitude)200);
        Craft craft = world.Crafts[0];
        world.Apply(craft.Id, garbage);
        return craft.Input == new CraftInput(new(0, 1, -1), 0)
            && !world.Apply(noSuchCraft, default);
    }

    static bool RejectsCutSnapshots(Content core, byte[] snapshot) =>
        new[] { 0, 1, 40, 100, snapshot.Length - 1 }
            .All(length => IsRejected(core, snapshot[..length]));

    static bool IsRejected(Content core, byte[] snapshot)
    {
        try
        {
            World.Load(core, snapshot);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }
}
