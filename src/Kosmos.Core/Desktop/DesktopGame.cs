using System.Diagnostics;
using Kosmos.Network;
using Kosmos.Rendering;

namespace Kosmos.Desktop;

/// <summary>
/// Wspólny program dla Windows i Linuksa: parametry, pętla gry i błędy.
/// </summary>
public static class DesktopGame
{
    const int MinimizedPause = 50;      // ms, żeby nie kręcić pustej pętli

    /// <summary>
    /// Uruchamia grę, z parametrem --test same testy bez okna, a z --serwer
    /// i ewentualnym numerem portu sam serwer.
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
        if (arguments is ["--test"]) return SelfCheck.Run(mods);
        try
        {
            Content content = Content.Load(mods, playerMods);
            if (arguments is ["--serwer", ..])
                Server.Run(content, PortFrom(arguments));
            else
                Play(content, openWindow);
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
                    $"To nie jest numer portu: {arguments[1]}");

    static void Play(Content content, Func<IWindow> openWindow)
    {
        using IWindow window = openWindow();
        using Renderer renderer = window.CreateRenderer();
        var game = new Game(renderer, content);
        long lastFrame = Stopwatch.GetTimestamp();
        while (window.ProcessEvents() && !game.Finished)
        {
            while (window.Input.TryTakeCommand(out Command command))
                game.Do(command);

            long now = Stopwatch.GetTimestamp();
            var elapsed = Stopwatch.GetElapsedTime(lastFrame, now);
            lastFrame = now;
            game.Frame(
                (float)elapsed.TotalSeconds,
                window.Input.TakeControls(),
                window.Width,
                window.Height);
            if (window.Width == 0 || window.Height == 0)
                Thread.Sleep(MinimizedPause);
        }
    }
}
