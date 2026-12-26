using System.Diagnostics;
using System.Numerics;
using System.Text;

namespace Kosmos;

/// <summary>
/// FreeOrbit --test: sprawdza fizykę i mody bez okna i karty graficznej.
/// </summary>
public static partial class SelfCheck
{
    // Wynik grupy trafia na ekran w całości, bo grupy liczą się naraz.
    [ThreadStatic] static StringWriter? report;

    /// <summary>Uruchamia testy i wypisuje wyniki.</summary>
    /// <param name="modsFolder">Folder z modami gry.</param>
    /// <param name="only">Nazwa jednej grupy; null = wszystkie.</param>
    /// <returns>Kod wyjścia procesu: 0, gdy wszystko przeszło.</returns>
    public static int Run(string modsFolder, string? only = null)
    {
        if (!OperatingSystem.IsIOS()) Console.OutputEncoding = Encoding.UTF8;
        Content core = Content.Load(modsFolder);
        (string Name, Action Check)[] groups =
        [
            ("zawartosc", () => CheckContent(core)),
            ("liczby", CheckNumbers),
            ("cialo", () => CheckSingleBody(core)),
            ("orbity", () => CheckManyBodies(core)),
            ("lot", () => CheckFlight(core)),
            ("ziemia", () => CheckEarth(core)),
            ("zderzenia", () => CheckContact(core)),
            ("prad", () => CheckPower(core)),
            ("slad", CheckWake),
            ("siec", () => CheckNetwork(core)),
            ("gracze", () => CheckMultiplayer(core)),
            ("mody", () => CheckMods(modsFolder)),
            ("kod", () => CheckCode(modsFolder)),
            ("obraz", () => CheckVisuals(core)),
            ("mapy", () => CheckMaps(core)),
            ("pierscienie", CheckRingSpot),
            ("gaz", () => CheckGas(core)),
            ("niebo", () => CheckSky(core)),
            ("muzyka", () => CheckMusic(core)),
            ("dotyk", CheckTouch),
        ];
        var chosen = groups.Where(g => only == null || g.Name == only)
            .ToArray();
        if (chosen.Length == 0)
        {
            Console.WriteLine("Nie ma takiej grupy. Są: "
                + string.Join(", ", groups.Select(g => g.Name)));
            return 1;
        }
        // Własny wątek dla każdej, bo niektóre same czekają na inne.
        Task<bool>[] running =
        [
            .. chosen.Select(g => Task.Factory.StartNew(
                () => RunGroup(g.Name, g.Check),
                TaskCreationOptions.LongRunning)),
        ];
        bool passed = running.Select(group => group.Result).ToArray()
            .All(fine => fine);
        Console.WriteLine($"test numer {BuildNumber.CountTest()}, "
            + $"wersja {BuildNumber.Value}");
        if (passed) Console.WriteLine("Wszystko OK");
        return passed ? 0 : 1;
    }

    static bool RunGroup(string name, Action check)
    {
        long start = Stopwatch.GetTimestamp();
        report = new();
        bool passed = true;
        try
        {
            check();
        }
        catch (Exception e)
        {
            passed = false;
            if (e is not CheckFailedException)
                report.WriteLine($"BŁĄD {name}: {e}");
        }
        double seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
        lock (Console.Out)
            Console.WriteLine($"--- {name}, {seconds:F1} s\n{report}");
        return passed;
    }

    static void CheckContent(Content core) => Check(
        "zawartość gry",
        core.Errors.Count == 0,
        $"mody: {string.Join(", ", core.Mods)}; "
            + $"ciał {core.Bodies.Count}, rakiet {core.Rockets.Count}");

    sealed class CheckFailedException : Exception;

    static void Check(string name, bool passed, string detail)
    {
        string mark = passed ? "OK  " : "BŁĄD";
        Note($"{mark} {name}: {detail}");
        if (!passed) throw new CheckFailedException();
    }

    static void Note(string line) =>
        (report ?? Console.Out).WriteLine(line);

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
        // Pusty człon odpada, dopóki następny ma czym lecieć.
        bool spent = craft.Fuel == 0 && craft.Rocket.Next?.Thrust > 0;
        world.Apply(craft.Id, new(
            steer, throttle, hold,
            (byte)(craft.Dropped + (spent ? 1 : 0))));
        world.Advance();
    }
}
