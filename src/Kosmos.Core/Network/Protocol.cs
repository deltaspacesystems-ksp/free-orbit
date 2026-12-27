namespace Kosmos.Network;

/// <summary>Rodzaj wiadomości, zawsze w jej pierwszym bajcie.</summary>
enum MessageKind : byte
{
    /// <summary>Gość: wersja, mody, imię i rakieta.</summary>
    Hello = 1,

    /// <summary>Gość: numer statku i jego sterowanie.</summary>
    Steer,

    /// <summary>Gość: jakie chce przyspieszenie czasu.</summary>
    Wish,

    /// <summary>Gość: nowa rakieta zamiast obecnej.</summary>
    Restart,

    /// <summary>Gospodarz: polecenia na jeden takt, dla wszystkich.</summary>
    Turn,

    /// <summary>Gospodarz: pełny świat po ostatnim takcie.</summary>
    State,

    /// <summary>Gospodarz: pogoda i lista graczy.</summary>
    Roster,

    /// <summary>Gospodarz: powód odmowy, <see cref="Refusal"/>.</summary>
    Refused,
}

/// <summary>Dlaczego gospodarz nie przyjął gracza.</summary>
enum Refusal : byte
{
    /// <summary>Inna wersja gry.</summary>
    Version = 1,

    /// <summary>Inny zestaw modów.</summary>
    Mods,

    /// <summary>Nie ma miejsca.</summary>
    Full,

    /// <summary>Nieznana rakieta albo miejsce startu.</summary>
    Choice,
}

/// <summary>Czym i skąd gracz startuje.</summary>
/// <param name="RocketId">Nazwa pliku rakiety bez ".json".</param>
/// <param name="Body">Numer ciała.</param>
/// <param name="Site">Numer miejsca startu na nim.</param>
readonly record struct Loadout(string RocketId, int Body, int Site)
{
    /// <summary>Czy jest taka rakieta i takie miejsce.</summary>
    public bool ExistsIn(World world) =>
        world.Content.Rockets.ContainsKey(RocketId)
        && Body >= 0 && Body < world.System.Bodies.Length
        && Site >= 0 && Site < world.System.Bodies[Body].LaunchSites.Length;

    public void Write(BinaryWriter writer)
    {
        writer.Write(RocketId);
        writer.Write(Body);
        writer.Write(Site);
    }

    public static Loadout Read(BinaryReader reader) =>
        new(reader.ReadString(), reader.ReadInt32(), reader.ReadInt32());
}

/// <summary>To, co muszą zgodnie rozumieć obie strony.</summary>
static class Protocol
{
    /// <summary>Port, gdy gracz nie poda innego.</summary>
    public const int DefaultPort = 24680;

    /// <summary>Rośnie przy każdej zmianie wiadomości i fizyki.</summary>
    public const int Version = 12;

    /// <summary>Najdłuższa wiadomość od gościa, bajty.</summary>
    public const int LongestFromGuest = 1024;

    /// <summary>
    /// Najdłuższa wiadomość od gospodarza, bajty: migawka pełnego świata
    /// ze stanem modów i zapasem.
    /// </summary>
    public const int LongestFromHost = 1 << 20;

    const int LongestName = 16;

    /// <summary>Składa wiadomość.</summary>
    public static byte[] Message(
        MessageKind kind, Action<BinaryWriter>? write = null)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((byte)kind);
        write?.Invoke(writer);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Otwiera wiadomość do czytania, już za rodzajem.</summary>
    public static BinaryReader Open(byte[] message, out MessageKind kind)
    {
        var reader = new BinaryReader(new MemoryStream(message));
        kind = (MessageKind)reader.ReadByte();
        return reader;
    }

    /// <summary>
    /// Czy to błąd, który robią złe dane z sieci, a nie sama gra.
    /// </summary>
    public static bool IsBadData(Exception error) =>
        error is IOException or InvalidDataException or FormatException
            or InvalidOperationException;

    /// <summary>
    /// Imię bezpieczne do pokazania: tylko litery, cyfry i kilka znaków,
    /// najwyżej 16.
    /// </summary>
    public static string CleanName(string name)
    {
        string kept = string.Concat(name
            .Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_')
            .Take(LongestName)).Trim();
        return kept == "" ? "Player" : kept;
    }
}
