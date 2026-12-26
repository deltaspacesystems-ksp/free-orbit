using System.Diagnostics;
using Kosmos.Checks;
using Kosmos.Modding;
using Kosmos.Network;

namespace Kosmos;

// Mody w C#: interpreter liczy jak .NET, stan przetrwa zapis i sieć, a zły
// mod nie zepsuje gry.
public static partial class SelfCheck
{
    static void CheckCode(string modsFolder)
    {
        CheckLanguage();
        string folder =
            Directory.CreateTempSubdirectory("kosmos-test-").FullName;
        try
        {
            AddCodeMod(folder, "dobry", "Kosmos.TestMod.dll");
            AddCodeMod(folder, "zly", "Kosmos.BadMod.dll");
            WriteFile(Path.Combine(folder, "smiec/mod.json"), ModInfoFile);
            WriteFile(Path.Combine(folder, "smiec/code/x.dll"), "to nie DLL");
            // Gracz może mieć własne mody z kodem.
            int others = Content.Load(modsFolder).Code.Count;
            Content content = Content.Load(modsFolder, folder);
            foreach (string error in content.Errors)
                Note($"       {error}");
            Check(
                "mod w C# nie sięgnie poza grę",
                content.Code.Count == others + 1 && content.Errors.Count == 2
                    && content.Errors[1].Contains("System.IO.File"),
                $"wczytane {content.Code.Count - others}, "
                + $"odrzucone {content.Errors.Count}");
            CheckModState(content);
            CheckModInNetwork(content);
            CheckBrokenMods(content);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    static byte[] Embedded(string name)
    {
        using Stream stream =
            typeof(SelfCheck).Assembly.GetManifestResourceStream(name)!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    static void AddCodeMod(string folder, string mod, string file)
    {
        WriteFile(Path.Combine(folder, mod, "mod.json"), ModInfoFile);
        string code = Path.Combine(folder, mod, "code");
        Directory.CreateDirectory(code);
        File.WriteAllBytes(Path.Combine(code, file), Embedded(file));
    }

    static void CheckLanguage()
    {
        var program =
            new ModProgram("Test", [Embedded("Kosmos.TestMod.dll")]);
        program.CheckLibrary();
        CheckSpeed(program);
        string[] expected = Language.Results().Split('\n');
        string[] actual = Machine.Evaluate(
            program, "Kosmos.Checks.Language", "Results").Split('\n');
        foreach (var (wanted, got) in expected.Zip(actual))
            if (wanted != got)
                Note($"       .NET: {wanted}\n       mod:  {got}");
        Check(
            "interpreter modów liczy tak samo jak .NET",
            expected.SequenceEqual(actual),
            $"{expected.Length} prób języka C#");
    }

    // Pierwsze przebiegi się nie liczą: tłumaczą kod i rozgrzewają pamięć.
    static void CheckSpeed(ModProgram program)
    {
        const int warmUp = 20, runs = 60;
        string expected = Workload.Results();
        var times = new double[warmUp + runs];
        bool same = true;
        for (int i = 0; i < times.Length; i++)
        {
            long started = Stopwatch.GetTimestamp();
            same &= expected == Machine.Evaluate(
                program, "Kosmos.Checks.Workload", "Results");
            times[i] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
        Check(
            "rachunki moda jak w .NET", same,
            $"{times.Skip(warmUp).Order().ElementAt(runs / 2):F2} ms "
            + "na zestaw");
    }

    static World WorldWithMod(Content content)
    {
        var world = new World(content);
        world.Spawn("iskra", IndexOf(world.System, "Ziemia"));
        return world;
    }

    static void CheckModState(Content content)
    {
        World world = WorldWithMod(content);
        for (int i = 0; i < 333; i++) world.Advance();
        byte[] snapshot = world.Save();
        World copy = World.Load(content, snapshot);
        for (int i = 0; i < 333; i++)
        {
            world.Advance();
            copy.Advance();
        }
        Craft craft = world.Crafts[0];
        Check(
            "mod w C# wpływa na świat i pisze na ekranie",
            craft.Height > 10 && !craft.Landed
                && world.ModScreen.RowsFor(craft).Any(),
            $"wypchnął rakietę bez silnika na {craft.Height:F0} m");
        Check(
            "stan moda wraca z zapisu",
            world.Save().AsSpan().SequenceEqual(copy.Save()),
            $"zapis {snapshot.Length} B, zgodny po 333 taktach");
        CheckBrokenState(content, snapshot);
    }

    // Migawka może przyjść od obcego, więc nie może wywrócić gry.
    static void CheckBrokenState(Content content, byte[] snapshot)
    {
        var random = new Random(5);
        int refused = 0, failed = 0;
        for (int i = 0; i < 400; i++)
        {
            byte[] broken = [.. snapshot];
            broken[random.Next(500, broken.Length)] = (byte)random.Next(256);
            try
            {
                World world = World.Load(content, broken);
                for (int tick = 0; tick < 30; tick++) world.Advance();
                if (world.ModFailures.Any()) failed++;
            }
            catch (InvalidDataException)
            {
                refused++;
            }
        }
        Check(
            "zepsuty stan moda nie wywraca gry", refused > 0,
            $"400 uszkodzeń: {refused} odrzuconych, {failed} wyłączyło mod");
    }

    static void CheckModInNetwork(Content content)
    {
        using Host host = OpenGame(content);
        for (int i = 0; i < 120; i++) host.Step();
        using var ada = new Guest(
            content, $"127.0.0.1:{host.Port}", "Ada",
            LaunchFrom(host.World, "husarz"));
        Meet(host, ada);
        int joined = (int)host.World.Ticks;
        Until(host, [ada], () => host.World.Ticks > joined + 400);
        Check(
            "gość liczy mody tak samo jak gospodarz",
            SameWorldAfterCatchUp(host, ada) && ada.Corrections == 0
                && !host.World.ModFailures.Any(),
            $"dołączył w takcie {joined}, bez poprawek");
    }

    static void CheckBrokenMods(Content content)
    {
        foreach (double throttle in new[] { 0.125, 0.25, 0.375, 0.5 })
        {
            World world = WorldWithMod(content);
            for (int i = 0; i < 20; i++)
                Fly(world, world.Crafts[0], default, throttle);
            Check(
                "zepsuty mod zostaje wyłączony",
                world.ModFailures.Count() == 1 && world.Ticks == 20,
                world.ModFailures.FirstOrDefault() ?? "działa dalej");
        }
    }
}
