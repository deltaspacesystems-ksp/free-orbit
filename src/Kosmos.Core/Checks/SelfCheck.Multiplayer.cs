using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Kosmos.Network;

namespace Kosmos;

// Prawdziwe połączenia, ale tylko w obrębie tego komputera.
public static partial class SelfCheck
{
    static void CheckMultiplayer(Content core)
    {
        CheckFleet(core);
        using Host host = OpenGame(core);
        string address = $"127.0.0.1:{host.Port}";
        Loadout husar = LaunchFrom(host.World, "husarz");

        using var ada = new Guest(core, address, "Ada", husar);
        Meet(host, ada);
        using var jan = new Guest(core, address, "Jan\n<b>", husar);
        Meet(host, jan, ada);
        Check(
            "gracze widzą się nawzajem",
            host.Players.Count == 3 && ada.Players.Count == 3
                && jan.Players[2].Name == "Janb"
                && host.World.Crafts.Count == 3,
            string.Join(", ", jan.Players.Select(player => player.Name)));

        FlyTogether(host, ada, jan);
        CheckWarp(host, ada, jan);
        CheckCorrection(host, ada);
        CheckRestart(host, ada, jan);

        jan.Dispose();
        Until(
            host, [ada],
            () => ada.World.Crafts.Count == 2 && ada.Players.Count == 2);
        Check(
            "statek znika razem z graczem",
            SameWorldAfterCatchUp(host, ada),
            $"zostali {ada.Players[0].Name} i {ada.Players[1].Name}");
        CheckRefusals(core, host, address, husar);
    }

    static Loadout LaunchFrom(World world, string rocketId) => new(
        rocketId, world.System.Home, Site: 0);

    static Host OpenGame(Content core)
    {
        var world = new World(core);
        Loadout own = LaunchFrom(world, "iskra");
        world.Spawn(own.RocketId, own.Body, own.Site);
        var host = new Host(world, Forecast.Cumulus, 0, "Ola", own);
        host.Listen(port: 0, onlyThisComputer: true);
        return host;
    }

    static void CheckFleet(Content core)
    {
        var world = new World(core);
        Loadout at = LaunchFrom(world, "iskra");
        Craft first = world.Spawn(at.RocketId, at.Body, at.Site);
        world.Spawn(at.RocketId, at.Body, at.Site);
        Craft last = world.Spawn(at.RocketId, at.Body, at.Site);
        Vector3D before = last.Position;
        double apart = (last.Position - first.Position).Length;
        world.Remove(2);
        Check(
            "statki stoją obok siebie i można je usuwać",
            // Miejsce zajęte przez wyrzutnię zostaje puste.
            apart is > 100 and < 200 && !last.TouchedSolids().Any()
                && last.Position == before
                && last.Index == 1 && !world.Remove(2),
            $"trzeci stoi {apart:F0} m od pierwszego");
    }

    static void Follow(Guest[] guests)
    {
        foreach (Guest guest in guests)
        {
            guest.Poll();
            while (guest.Step()) { }
        }
        Thread.Sleep(1);
    }

    // Kręci grą wszystkich, aż coś się stanie; zawieszenie to błąd testu.
    static void Until(Host host, Guest[] guests, Func<bool> done)
    {
        // s; 600 taktów trwa tu 9 s, bo Sleep(1) w Windows śpi do 16 ms.
        const int patience = 30;
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            if (clock.Elapsed.TotalSeconds > patience)
                Check("gra w sieci", false, "nikt nie odpowiada");
            host.Poll();
            host.Step();
            Follow(guests);
        }
    }

    static void Meet(Host host, Guest joining, params Guest[] others) =>
        Until(
            host, [joining, .. others],
            () => joining.Ready && Array.TrueForAll(
                others, guest => guest.Players.Count == host.Players.Count));

    // Gospodarz staje, a goście doganiają go co do taktu.
    static bool SameWorldAfterCatchUp(Host host, params Guest[] guests)
    {
        const int patience = 10;        // s
        var clock = Stopwatch.StartNew();
        while (Array.Exists(
                guests, guest => guest.World.Ticks < host.World.Ticks)
            && clock.Elapsed.TotalSeconds < patience) Follow(guests);
        byte[] world = host.World.Save();
        return Array.TrueForAll(
            guests,
            guest => guest.World.Save().AsSpan().SequenceEqual(world));
    }

    static void FlyTogether(Host host, Guest ada, Guest jan)
    {
        Until(host, [ada, jan], () =>
        {
            // Jak w grze, co klatkę: po 15 s ciszy gospodarz rozłącza.
            ada.Steer(new(default, 1, Attitude.Vertical));
            jan.Steer(new(new(0, 1, 0), 0.9));
            return host.World.Ticks > 600;
        });
        bool same = SameWorldAfterCatchUp(host, ada, jan);
        Craft flown = host.World.Find(ada.ShipId)!;
        Check(
            "wszyscy liczą ten sam świat",
            same && ada.Corrections + jan.Corrections == 0
                && flown.Height > 50,
            $"{host.World.Ticks} taktów, Ada {flown.Height:F0} m nad "
            + "gruntem, bez poprawek");
    }

    static void CheckWarp(Host host, Guest ada, Guest jan)
    {
        host.Wish = 4;
        ada.Wish = 2;
        Until(host, [ada, jan], () => host.Players[1].Warp == 2);
        bool slowest = host.World.Warp == 1;
        jan.Wish = 4;
        Until(host, [ada, jan], () => host.World.Warp == 2);
        bool same = SameWorldAfterCatchUp(host, ada, jan);
        Check(
            "czas płynie według najwolniejszego życzenia",
            slowest && same && ada.World.Warp == 2,
            "życzenia 4, 2 i 4 dają 2");
        host.Wish = 1;
    }

    // Udaje komputer, który zaokrągla inaczej.
    static void CheckCorrection(Host host, Guest ada)
    {
        int slot = ada.World.Find(ada.ShipId)!.Slot;
        ada.World.System.State.Velocities[slot] += new Vector3D(1, 0, 0);
        Until(host, [ada], () => ada.Corrections > 0);
        Check(
            "migawka poprawia rozjechany świat",
            SameWorldAfterCatchUp(host, ada) && ada.Corrections == 1,
            "różnica 1 m/s zniknęła");
    }

    static void CheckRestart(Host host, Guest ada, Guest jan)
    {
        int before = ada.ShipId;
        ada.Restart();
        Until(host, [ada, jan], () => ada.ShipId != before);
        bool same = SameWorldAfterCatchUp(host, ada, jan);
        Craft fresh = ada.World.Find(ada.ShipId)!;
        Check(
            "gracz dostaje nową rakietę",
            same && fresh.Landed && !fresh.Burning
                && ada.World.Find(before) == null,
            $"statek {before} zamieniony na {ada.ShipId}");
    }

    static void CheckRefusals(
        Content core, Host host, string address, Loadout loadout)
    {
        string? Try(Content content, Loadout wanted)
        {
            using var guest = new Guest(content, address, "Ewa", wanted);
            Until(host, [guest], () => guest.Ended != null || guest.Ready);
            return guest.Ended;
        }
        string? mods = Try(core.With(core.Bodies), loadout);
        string? rocket = Try(core, loadout with { RocketId = "../x" });
        int before = host.Players.Count;
        SendGarbage(host);
        Check(
            "obcy i uszkodzone dane nie wchodzą do gry",
            mods != null && rocket != null && host.Players.Count == before
                && Guest.SplitAddress("[::1]:5") == ("::1", 5)
                && Guest.SplitAddress("a.pl").Port == Protocol.DefaultPort,
            $"„{mods}”, „{rocket}”, losowe bajty");
    }

    static void SendGarbage(Host host)
    {
        var random = new Random(7);
        var bytes = new byte[600];
        for (int i = 0; i < 40; i++)
        {
            using var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            socket.Connect(IPAddress.Loopback, host.Port);
            random.NextBytes(bytes);
            // Co druga paczka ma dobrą długość i dopiero w środku śmieci.
            if (i % 2 == 0)
                BitConverter.TryWriteBytes(bytes, bytes.Length - sizeof(int));
            if (i % 4 == 0) bytes[4] = (byte)MessageKind.Hello;
            socket.Send(bytes);
            for (int frame = 0; frame < 5; frame++)
            {
                host.Poll();
                host.Step();
            }
        }
    }
}
