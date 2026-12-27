namespace Kosmos.Interface;

/// <summary>
/// Jedno ustawienie z listą wartości do wyboru. Nowe wystarczy dopisać
/// tutaj, a samo pojawi się na ekranie i w pliku.
/// </summary>
/// <param name="Key">Nazwa w pliku.</param>
/// <param name="Name">Nazwa na ekranie.</param>
/// <param name="Choices">Wartości i ich nazwy.</param>
/// <param name="Usual">Wartość, dopóki gracz nic nie wybrał.</param>
/// <param name="ByQuality">
/// Wartości przy niskiej, średniej i wysokiej jakości; brak = nie zależy.
/// </param>
sealed record Option(
    string Key,
    string Name,
    (int Value, string Label)[] Choices,
    int Usual,
    int[]? ByQuality = null)
{
    // Z --telefon na komputerze widać to, co zobaczy gracz na telefonie.
    static readonly bool phone = OperatingSystem.IsIOS()
        || Environment.GetCommandLineArgs().Contains("--telefon");

    // Telefon ma słabszą kartę i mniejszy ekran.
    static Option ByLevel(
        string key, string name, (int, string)[] choices,
        params int[] levels) =>
        new(key, name, choices, levels[phone ? 0 : 1], levels);

    /// <summary>Ostrość całego obrazu w procentach; 0 = dobierana.</summary>
    public static readonly Option Sharpness = new(
        "ostrosc", "Sharpness",
        [
            (0, "automatic"), (60, "60%"), (75, "75%"),
            (100, "100%"), (140, "100%, fine clouds"),
        ],
        0);

    /// <summary>Klatki na sekundę; 0 = tyle, co ekran.</summary>
    public static readonly Option FrameRate = new(
        "klatki", "Frame rate",
        [(30, "30 fps"), (0, "match display")],
        phone ? 30 : 0);

    /// <summary>Próbki na promień w chmurach.</summary>
    public static readonly Option Clouds = ByLevel(
        "chmury", "Clouds",
        [
            (40, "low"), (54, "normal"), (72, "high"),
            (110, "ultra"),
        ],
        54, 72, 110);

    /// <summary>Czy rosną drzewa.</summary>
    public static readonly Option Trees = ByLevel(
        "drzewa", "Trees", [(0, "off"), (1, "on")], 0, 1, 1);

    /// <summary>Bok mapy cienia rakiet i budynków, punkty.</summary>
    public static readonly Option Shadows = ByLevel(
        "cienie", "Vessel shadows",
        [(1024, "soft"), (2048, "sharp"), (4096, "sharpest")],
        1024, 2048, 4096);

    /// <summary>Czy słońce błyszczy w obiektywie.</summary>
    public static readonly Option Flare = new(
        "blask", "Sun glare", [(0, "off"), (1, "on")], 1);

    /// <summary>Czy pokazywać klatki i czas pracy karty.</summary>
    public static readonly Option Statistics = new(
        "licznik", "FPS counter", [(0, "off"), (1, "on")], 0);

    /// <summary>Wielkość napisów i przycisków, procent.</summary>
    public static readonly Option Size = new(
        "wielkosc", "Size",
        [
            (80, "80%"), (90, "90%"), (100, "100%"), (110, "110%"),
            (125, "125%"), (140, "140%"), (160, "160%"),
        ],
        phone ? 125 : 100);

    /// <summary>Co gra pokazuje dookoła wyspy z kamerą iPhone'a.</summary>
    public static readonly Option Island = new(
        "wyspa", "Dynamic Island", [(0, "nothing"), (1, "fuel and power")], 1);

    /// <summary>Drgania kamery od przeciążenia, procent.</summary>
    public static readonly Option Shake = new(
        "drgania", "Camera shake",
        [(0, "off"), (50, "light"), (100, "normal"), (170, "strong")], 100);

    /// <summary>Głośność silników, procent.</summary>
    public static readonly Option Engines = new(
        "silniki", "Engines",
        [(0, "off"), (30, "30%"), (60, "60%"), (100, "100%")], 60);

    /// <summary>Ustawienia obrazu w kolejności na ekranie.</summary>
    public static readonly Option[] Picture =
        [Sharpness, FrameRate, Clouds, Trees, Shadows, Flare, Shake, Statistics];

    /// <summary>Nazwy poziomów z <see cref="ByQuality"/>.</summary>
    public static readonly string[] Levels = ["low", "medium", "high"];

    /// <summary>Nazwa wartości.</summary>
    public string LabelOf(int value) =>
        Array.Find(Choices, choice => choice.Value == value).Label;

    /// <summary>Czy taka wartość jest na liście.</summary>
    public bool Has(int value) =>
        Array.Exists(Choices, choice => choice.Value == value);

    /// <summary>Następna wartość, a po ostatniej pierwsza.</summary>
    public int After(int value) => Choices[
        (Array.FindIndex(Choices, choice => choice.Value == value) + 1)
            % Choices.Length].Value;
}
