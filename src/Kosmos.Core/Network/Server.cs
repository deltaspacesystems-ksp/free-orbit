using System.Diagnostics;

namespace Kosmos.Network;

/// <summary>
/// FreeOrbit --serwer: sam gospodarz, bez okna i karty graficznej. Świat stoi,
/// dopóki nikt nie gra.
/// </summary>
static class Server
{
    /// <summary>Działa, aż ktoś zamknie program.</summary>
    /// <param name="content">Mody; gracze muszą mieć te same.</param>
    /// <param name="port">Port TCP.</param>
    public static void Run(Content content, int port)
    {
        var world = new World(content);
        int body = Array.FindIndex(
            world.System.Bodies, candidate => candidate.LaunchSites.Length > 0);
        world.WaitForMorning(body, site: 0);
        using var host = new Host(world, Forecast.Cumulus, world.Time);
        host.Listen(port);
        Console.WriteLine($"Serwer czeka na porcie {host.Port}.");

        string shown = "";
        var clock = Stopwatch.StartNew();
        double done = 0;
        while (true)
        {
            host.Poll();
            // Po uśpieniu komputera nie nadrabiamy całej przerwy.
            done = Math.Max(done, clock.Elapsed.TotalSeconds - 1);
            while (done + World.Tick <= clock.Elapsed.TotalSeconds)
            {
                host.Step();
                done += World.Tick;
            }
            string players = string.Join(
                ", ", host.Players.Select(player => player.Name));
            if (players != shown) Console.WriteLine($"Gracze: {players}");
            shown = players;
            Thread.Sleep(2);
        }
    }
}
