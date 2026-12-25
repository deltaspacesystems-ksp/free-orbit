using System.Numerics;
using System.Text;

namespace Kosmos;

/// <summary>
/// FreeOrbit --test: sprawdza fizykę i mody bez okna i karty graficznej.
/// </summary>
public static partial class SelfCheck
{
    /// <summary>Uruchamia wszystkie testy i wypisuje wyniki.</summary>
    /// <returns>Kod wyjścia procesu: 0, gdy wszystko przeszło.</returns>
    public static int Run(string modsFolder)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Content core = Content.Load(modsFolder);
        Check(
            "zawartość gry",
            core.Errors.Count == 0,
            $"mody: {string.Join(", ", core.Mods)}; "
            + $"ciał {core.Bodies.Count}, rakiet {core.Rockets.Count}");
        try
        {
            CheckSingleBody(core);
            CheckManyBodies(core);
            CheckFlight(core);
            CheckEarth(core);
            CheckNetwork(core);
            CheckMultiplayer(core);
            CheckMods(modsFolder);
            CheckVisuals(core);
        }
        catch (CheckFailedException)
        {
            return 1;
        }
        Console.WriteLine("Wszystko OK");
        return 0;
    }

    sealed class CheckFailedException : Exception;

    static void Check(string name, bool passed, string detail)
    {
        string mark = passed ? "OK  " : "BŁĄD";
        Console.WriteLine($"{mark} {name}: {detail}");
        if (!passed) throw new CheckFailedException();
    }

    static int IndexOf(StarSystem system, string name) =>
        Array.FindIndex(system.Bodies, body => body.Name == name);

    // Jeden takt z podanym sterowaniem.
    static void Fly(
        World world,
        Craft craft,
        Vector3 steer,
        double throttle,
        Attitude hold = Attitude.Free)
    {
        world.Apply(craft.Id, new(steer, throttle, hold));
        world.Advance();
    }
}
