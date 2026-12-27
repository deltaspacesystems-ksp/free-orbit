using System.Diagnostics;
using Kosmos.Network;
using Kosmos.Rendering;
using Kosmos.Sound;

namespace Kosmos.Desktop;

/// <summary>
/// Wspólny program dla Windows i Linuksa: parametry, pętla gry i błędy.
/// </summary>
public static class DesktopGame
{
    const int MinimizedPause = 50;      // ms, żeby nie kręcić pustej pętli

    /// <summary>
    /// Folder na rzeczy gracza, zwykle %LOCALAPPDATA%\kosmos albo
    /// ~/.local/share/kosmos.
    /// </summary>
    public static string PlayerFolder => Path.Combine(
        // Bez DoNotVerify ścieżka jest pusta, gdy folderu jeszcze nie ma.
        Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify),
        "kosmos");

    /// <summary>
    /// Uruchamia grę, z parametrem --test same testy bez okna (i ewentualnie
    /// tylko wybraną grupę), a z --serwer i ewentualnym numerem portu sam
    /// serwer. O --proba mówi <see cref="Rehearsal"/>, a --shadery wskazuje
    /// folder, z którego wziąć shadery zamiast tych z programu.
    /// </summary>
    /// <param name="arguments">Parametry programu.</param>
    /// <param name="openWindow">Otwiera okno w danym systemie.</param>
    /// <param name="showError">
    /// Pokazuje błąd, po którym gra się zamyka. Wersja wydana nie ma konsoli,
    /// więc bez tego po prostu by zniknęła.
    /// </param>
    /// <param name="playerMods">
    /// Dodatkowy folder na mody, gdy do folderu gry nie da się pisać.
    /// </param>
    /// <returns>Kod wyjścia procesu.</returns>
    public static int Run(
        string[] arguments,
        Func<IWindow> openWindow,
        Action<string> showError,
        string? playerMods = null)
    {
        string mods = Path.Combine(AppContext.BaseDirectory, "mods");
        if (arguments is ["--test", ..])
            return SelfCheck.Run(mods, arguments.Skip(1)
                .FirstOrDefault(arg => arg != "--ukryte"));
        try
        {
            Content content = Content.Load(mods, playerMods);
            if (arguments is ["--serwer", ..])
                Server.Run(content, PortFrom(arguments));
            else
                Play(content, openWindow, arguments);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            showError(e.Message);
            return 1;
        }
    }

    static int PortFrom(string[] arguments) =>
        arguments.Length < 2
            ? Protocol.DefaultPort
            : ushort.TryParse(arguments[1], out ushort port)
                ? port
                : throw new ArgumentException(
                    $"Not a port number: {arguments[1]}");

    static void Play(
        Content content, Func<IWindow> openWindow, string[] arguments)
    {
        int shaders = Array.IndexOf(arguments, "--shadery") + 1;
        if (shaders > 0) Renderer.ShaderFolder = arguments[shaders];
        var rehearsal = Rehearsal.From(arguments);
        using IWindow window = openWindow();
        using Renderer renderer = window.CreateRenderer();
        // W próbie jest cicho: robi same obrazy.
        using var music = new Music(
            content.Tracks.Values,
            rehearsal == null ? window.OpenSpeaker : null);
        var game = new Game(renderer, content, music, PlayerFolder)
        {
            Touch = arguments.Contains("--dotyk")
                ? new(window.Input) : window.Touch,
        };
        if (rehearsal != null)
        {
            rehearsal.Play(game, renderer, window);
            return;
        }
        long lastFrame = Stopwatch.GetTimestamp();
        while (window.ProcessEvents() && !game.Finished)
        {
            while (window.Input.TryTakeCommand(out Command command))
                game.Do(command);

            long now = Stopwatch.GetTimestamp();
            var elapsed = Stopwatch.GetElapsedTime(lastFrame, now);
            lastFrame = now;
            game.SideInset = window.SideInset;
            game.IslandSide = window.IslandSide;
            game.OthersPlay = window.OthersPlay;
            game.Frame(
                (float)elapsed.TotalSeconds,
                window.Input.TakeControls(),
                window.Width,
                window.Height);
            if (window.Width == 0 || window.Height == 0)
                Thread.Sleep(MinimizedPause);
            WaitFor(game.ShortestFrame, now);
        }
    }

    // Rzadsze klatki oszczędzają baterię. Resztę czasu dolicza ekran, więc
    // czekamy trochę krócej, żeby nie spóźnić się na jego odświeżenie.
    static void WaitFor(float shortest, long started)
    {
        const double early = 0.01;      // s
        double left = shortest - early
            - Stopwatch.GetElapsedTime(started).TotalSeconds;
        if (left > 0) Thread.Sleep(TimeSpan.FromSeconds(left));
    }
}
