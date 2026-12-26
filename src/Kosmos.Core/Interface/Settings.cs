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

    /// <summary>Numer kąta na liście; nieznany to zwykły.</summary>
    [JsonIgnore]
    public int ViewNumber =>
        Array.IndexOf(ViewAngles, ViewAngle) is >= 0 and var number
            ? number
            : Array.IndexOf(ViewAngles, UsualViewAngle);

    /// <summary>Numer kroju pisma; nieznana nazwa to krój domyślny.</summary>
    [JsonIgnore]
    public int FaceNumber => Math.Max(
        Array.FindIndex(Typeface.All, face => face.Name == Font), 0);
}
