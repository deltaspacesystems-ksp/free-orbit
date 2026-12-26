using System.Text.Json.Serialization;

namespace Kosmos.Interface;

/// <summary>Ustawienia gracza, zapisywane w pliku.</summary>
sealed record Settings
{
    /// <summary>Nazwa kroju pisma, jak w <see cref="Typeface.All"/>.</summary>
    public string? Font { get; init; }

    /// <summary>Kąty widzenia w pionie do wyboru, stopnie.</summary>
    public static readonly int[] ViewAngles = [45, 60, 75, 90];

    const int UsualViewAngle = 60;

    /// <summary>Kąt widzenia w pionie, stopnie.</summary>
    public int ViewAngle { get; init; } = UsualViewAngle;

    const int UsualVolume = 40;

    /// <summary>
    /// Głośność muzyki w procentach; brak w starszym pliku = zwykła.
    /// </summary>
    public int? MusicVolume { get; init; }

    /// <summary>
    /// Wybrane wartości z <see cref="Option"/>, według ich nazw.
    /// </summary>
    public Dictionary<string, int>? Choices { get; init; }

    /// <summary>Wartość ustawienia; nieznana to zwykła.</summary>
    public int this[Option option] =>
        Choices != null && Choices.TryGetValue(option.Key, out int value)
            && option.Has(value) ? value : option.Usual;

    /// <summary>Te same ustawienia z inną wartością jednego.</summary>
    public Settings With(Option option, int value) => this with
    {
        Choices = new(Choices ?? []) { [option.Key] = value },
    };

    /// <summary>Poziom jakości obrazu; -1 = ułożony samemu.</summary>
    [JsonIgnore]
    public int Quality => Array.FindIndex(
        [0, 1, 2],
        level => Array.TrueForAll(
            Option.Picture,
            option => option.ByQuality == null
                || this[option] == option.ByQuality[level]));

    /// <summary>Ustawia wszystko według poziomu jakości.</summary>
    public Settings WithQuality(int level) => Option.Picture
        .Where(option => option.ByQuality != null)
        .Aggregate(this, (settings, option) =>
            settings.With(option, option.ByQuality![level]));

    /// <summary>Głośność muzyki od 0 do 1.</summary>
    [JsonIgnore]
    public float Loudness =>
        Math.Clamp(MusicVolume ?? UsualVolume, 0, 100) / 100f;

    /// <summary>Numer kąta na liście; nieznany to zwykły.</summary>
    [JsonIgnore]
    public int ViewNumber =>
        Array.IndexOf(ViewAngles, ViewAngle) is >= 0 and var number
            ? number
            : Array.IndexOf(ViewAngles, UsualViewAngle);

    /// <summary>Kąt z listy, stopnie.</summary>
    [JsonIgnore]
    public int ViewDegrees => ViewAngles[ViewNumber];

    /// <summary>Numer kroju pisma; nieznana nazwa to krój domyślny.</summary>
    [JsonIgnore]
    public int FaceNumber => Math.Max(
        Array.FindIndex(Typeface.All, face => face.Name == Font), 0);
}
