using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Kosmos.Interface;

[JsonSerializable(typeof(Dictionary<string, Spot>))]
[JsonSerializable(typeof(Settings))]
sealed partial class PlayerJson : JsonSerializerContext;

/// <summary>
/// Pliki z upodobaniami gracza. Bez nich gra działa tak samo, więc żaden
/// błąd nie może jej zatrzymać.
/// </summary>
static class PlayerFile
{
    /// <summary>
    /// Wczytuje plik; null, gdy go nie ma, jest zepsuty albo path to null.
    /// </summary>
    public static T? Read<T>(string? path, JsonTypeInfo<T> type)
        where T : class
    {
        if (path == null || !File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(path), type);
        }
        catch (Exception e) when (e
            is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Zapisuje plik.</summary>
    /// <returns>Czy się udało.</returns>
    public static bool Save<T>(
        string? path, T value, JsonTypeInfo<T> type)
    {
        if (path == null) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(value, type));
            return true;
        }
        catch (Exception e)
            when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
