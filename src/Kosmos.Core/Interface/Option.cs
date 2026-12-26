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
        "ostrosc", "Ostrość",
        [
            (0, "dobiera się sama"), (60, "60%"), (75, "75%"),
            (100, "100%"), (140, "100%, dokładne chmury"),
        ],
        0);

    /// <summary>Klatki na sekundę; 0 = tyle, co ekran.</summary>
    public static readonly Option FrameRate = new(
        "klatki", "Płynność",
        [(30, "30 klatek/s"), (0, "jak ekran")],
        phone ? 30 : 0);

    /// <summary>Próbki na promień w chmurach.</summary>
    public static readonly Option Clouds = ByLevel(
        "chmury", "Chmury",
        [
            (40, "oszczędne"), (54, "zwykłe"), (72, "dokładne"),
            (110, "najdokładniejsze"),
        ],
        54, 72, 110);

    /// <summary>Czy rosną drzewa.</summary>
    public static readonly Option Trees = ByLevel(
        "drzewa", "Drzewa", [(0, "nie"), (1, "tak")], 0, 1, 1);

    /// <summary>Bok mapy cienia rakiet i budynków, punkty.</summary>
    public static readonly Option Shadows = ByLevel(
        "cienie", "Cienie rakiet",
        [(1024, "miękkie"), (2048, "ostre"), (4096, "najostrzejsze")],
        1024, 2048, 4096);

    /// <summary>Czy słońce błyszczy w obiektywie.</summary>
    public static readonly Option Flare = new(
        "blask", "Blask słońca", [(0, "nie"), (1, "tak")], 1);

    /// <summary>Czy pokazywać klatki i czas pracy karty.</summary>
    public static readonly Option Statistics = new(
        "licznik", "Licznik klatek", [(0, "nie"), (1, "tak")], 0);

    /// <summary>Wielkość napisów i przycisków, procent.</summary>
    public static readonly Option Size = new(
        "wielkosc", "Wielkość",
        [
            (80, "80%"), (90, "90%"), (100, "100%"), (110, "110%"),
            (125, "125%"), (140, "140%"), (160, "160%"),
        ],
        phone ? 125 : 100);

    /// <summary>Co gra pokazuje dookoła wyspy z kamerą iPhone'a.</summary>
    public static readonly Option Island = new(
        "wyspa", "Dynamic Island", [(0, "nic"), (1, "paliwo i prąd")], 1);

    /// <summary>Drgania kamery od przeciążenia, procent.</summary>
    public static readonly Option Shake = new(
        "drgania", "Drgania kamery",
        [(0, "nie"), (50, "lekkie"), (100, "zwykłe"), (170, "mocne")], 100);

    /// <summary>Głośność silników, procent.</summary>
    public static readonly Option Engines = new(
        "silniki", "Silniki",
        [(0, "cisza"), (30, "30%"), (60, "60%"), (100, "100%")], 60);

    /// <summary>Ustawienia obrazu w kolejności na ekranie.</summary>
    public static readonly Option[] Picture =
        [Sharpness, FrameRate, Clouds, Trees, Shadows, Flare, Shake, Statistics];

    /// <summary>Nazwy poziomów z <see cref="ByQuality"/>.</summary>
    public static readonly string[] Levels = ["niska", "średnia", "wysoka"];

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
