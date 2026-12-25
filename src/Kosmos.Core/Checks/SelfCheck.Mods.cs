namespace Kosmos;

// Dobre mody zmieniają grę, a zepsute są pomijane z opisem błędu.
public static partial class SelfCheck
{
    const string ModInfoFile =
        """{ "format": 1, "name": "Test", "version": "1", }""";

    const string MiniMoon = """
        {
          "name": "Mini",
          "radius": 50000,
          "surfaceGravity": 0.5,
          "orbit": { "around": "skala", "distance": 9e5 },
          "look": {
            "lowland": "#808080",
            "highland": "#909090",
            "shallowWater": "#000000",
            "deepWater": "#000000",
            "ice": "#FFFFFF",
            "landBias": 1,
            "iceFrom": 2,
            "seed": 3
          }
        }
        """;

    // Ścieżka i treść plików; siedem modów, z tego sześć zepsutych.
    static readonly (string Path, string Text)[] TestMods =
    [
        ("a-dobry/mod.json", ModInfoFile),
        ("a-dobry/bodies/nova.json",
            """{ "name": "Nowa Nova", "atmosphere": { "density": 2 } }"""),
        ("a-dobry/bodies/mini.json", MiniMoon),
        ("b-literowka/mod.json", ModInfoFile),
        ("b-literowka/rockets/pionier.json", """{ "thurst": 1 }"""),
        ("c-kolo/mod.json", ModInfoFile),
        ("c-kolo/bodies/nova.json",
            """{ "orbit": { "around": "skala" } }"""),
        ("d-przyszlosc/mod.json",
            """{ "format": 99, "name": "Test", "version": "1" }"""),
        ("e-zakres/mod.json", ModInfoFile),
        ("e-zakres/bodies/nova.json",
            """{ "name": "Zepsuta", "radius": -1 }"""),
        ("f-kolor/mod.json", ModInfoFile),
        ("f-kolor/rockets/iskra.json",
            """{ "look": { "body": "czerwony" } }"""),
        ("g-pusty/czytaj.txt", "to nie jest mod"),
    ];

    static void CheckMods(string modsFolder)
    {
        string folder =
            Directory.CreateTempSubdirectory("kosmos-test-").FullName;
        try
        {
            foreach (var (path, text) in TestMods)
                WriteFile(Path.Combine(folder, path), text);
            CheckLoaded(Content.Load(modsFolder, folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    static void CheckLoaded(Content content)
    {
        Body nova = content.Bodies["nova"];
        Check(
            "mod zmienia tylko podane pola",
            nova is
            {
                Name: "Nowa Nova",
                Radius: 800_000,
                Atmosphere: { Density: 2, Height: 60_000 },
            },
            nova.Name);

        var system = new StarSystem(content.Bodies);
        int moonOfMoon = IndexOf(system, "Mini");
        Check(
            "mod dodaje księżyc księżyca",
            system.Parent[moonOfMoon] == IndexOf(system, "Skała"),
            $"{system.Bodies.Length} ciała");

        foreach (string error in content.Errors)
            Console.WriteLine($"       {error}");
        Check(
            "zepsute mody są pomijane z opisem",
            content.Errors.Count == 6 && content.Errors[0].Contains("thurst"),
            $"pominięte {content.Errors.Count} z 7");
    }

    static void WriteFile(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
