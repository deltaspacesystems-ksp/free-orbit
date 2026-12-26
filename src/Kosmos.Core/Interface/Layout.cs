namespace Kosmos.Interface;

/// <summary>Gdzie gracz postawił przyrząd.</summary>
/// <param name="X">Przesunięcie w prawo od miejsca domyślnego.</param>
/// <param name="Y">Przesunięcie w dół od miejsca domyślnego.</param>
/// <param name="Size">Powiększenie, 1 = zwykła wielkość.</param>
readonly record struct Spot(float X, float Y, float Size)
{
    /// <summary>Miejsce domyślne.</summary>
    public static readonly Spot Home = new(0, 0, 1);

    const float Smallest = 0.6f, Largest = 2;

    /// <summary>
    /// To samo miejsce, ale z przyrządem w całości na ekranie: układ mógł
    /// powstać w większym oknie albo ktoś poprawił plik ręcznie.
    /// </summary>
    /// <param name="home">Domyślny obszar przyrządu.</param>
    /// <param name="width">Szerokość ekranu.</param>
    /// <param name="height">Wysokość ekranu.</param>
    public Spot Fitted(Area home, float width, float height)
    {
        float fitting = Math.Min(width / home.Width, height / home.Height);
        float size = Math.Min(Math.Clamp(Size, Smallest, Largest), fitting);
        return new(
            Kept(home.X + X, width - home.Width * size) - home.X,
            Kept(home.Y + Y, height - home.Height * size) - home.Y,
            size);
    }

    // Zaokrąglenia mogą dać granicę odrobinę poniżej zera.
    static float Kept(float value, float most) =>
        Math.Clamp(value, 0, Math.Max(most, 0));

    /// <summary>Obszar na ekranie, który zajmuje tu przyrząd.</summary>
    public Area Of(Area home) => new(
        home.X + X, home.Y + Y, home.Width * Size, home.Height * Size);
}

/// <summary>Układ przyrządów gracza, zapisany w pliku.</summary>
/// <param name="path">Plik; brak = układ żyje tylko do końca gry.</param>
sealed class Layout(string? path)
{
    // Brak pliku albo zepsuty plik to po prostu układ domyślny.
    readonly Dictionary<string, Spot> spots =
        PlayerFile.Read(path, PlayerJson.Default.DictionaryStringSpot) ?? [];

    /// <summary>Miejsce przyrządu o podanej nazwie.</summary>
    public Spot this[string name]
    {
        get => spots.GetValueOrDefault(name, Spot.Home);
        set => spots[name] = value;
    }

    /// <summary>Wszystko wraca na miejsca domyślne.</summary>
    public void Reset() => spots.Clear();

    /// <summary>Zapisuje układ.</summary>
    /// <returns>Czy się udało; gra działa dalej i bez tego.</returns>
    public bool Save() => PlayerFile.Save(
        path, spots, PlayerJson.Default.DictionaryStringSpot);
}
