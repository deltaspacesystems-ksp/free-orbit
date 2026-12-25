using System.Net;
using System.Net.Sockets;

namespace Kosmos.Network;

/// <summary>
/// Gospodarz: ma prawdziwy świat, zbiera sterowanie wszystkich graczy
/// i rozsyła je co takt. Bez <see cref="Listen"/> to zwykła gra solo.
/// </summary>
sealed class Host : Session
{
    /// <summary>Najwięcej graczy naraz, z gospodarzem.</summary>
    public const int MaxPlayers = 32;

    // Tyle połączeń może czekać na przywitanie.
    const int MaxWaiting = 16;

    // Co tyle taktów goście porównują swój świat z migawką.
    const int StateEvery = 100;

    // Najkrótsza przerwa między nowymi rakietami jednego gracza, takty.
    const int RestartPause = 50;

    // Jeden gracz przy stole. Link to null u gospodarza.
    sealed class Seat(Connection? link, string name, Loadout loadout)
    {
        public readonly Connection? Link = link;
        public readonly string Name = name;
        public readonly Loadout Loadout = loadout;
        public int CraftId;
        public int Warp = 1;
        public CraftInput Input;
        public bool WantsCraft = true;
        public bool Joined;             // dostał już migawkę
        public long LastSpawn = -RestartPause - 1;
    }

    readonly List<Seat> seats = [];
    readonly List<Connection> waiting = [];

    // Odprawione z powodem; żyją jeszcze chwilę, żeby powód doszedł.
    readonly List<(Connection Link, long Until)> refused = [];
    readonly List<int> abandoned = [];  // statki tych, którzy wyszli
    readonly Seat? own;
    Socket? listener;
    int nextCraft;
    bool rosterChanged = true;

    /// <summary>Zaczyna rozgrywkę w gotowym świecie.</summary>
    /// <param name="world">
    /// Świat; pierwszy statek należy do gospodarza, a gdy nie ma żadnego,
    /// to serwer bez własnego gracza.
    /// </param>
    /// <param name="forecast">Pogoda na początku.</param>
    /// <param name="weatherSince">Czas świata, w którym była, s.</param>
    /// <param name="name">Imię gospodarza.</param>
    /// <param name="loadout">Jego rakieta i miejsce startu.</param>
    public Host(
        World world,
        Forecast forecast,
        double weatherSince,
        string name = "",
        Loadout loadout = default)
    {
        World = world;
        Forecast = forecast;
        WeatherSince = weatherSince;
        nextCraft = world.Crafts.Select(craft => craft.Id)
            .DefaultIfEmpty(0).Max() + 1;
        if (world.Crafts.Count == 0) return;

        Craft ship = world.Crafts[0];
        own = new(null, Protocol.CleanName(name), loadout)
        {
            CraftId    = ship.Id,
            Input      = ship.Input,
            Warp       = world.Warp,
            WantsCraft = false,
            Joined     = true,
        };
        seats.Add(own);
        ShipId = ship.Id;
        UpdateRoster();
    }

    /// <inheritdoc/>
    public override bool Shared => listener != null;

    /// <summary>Port, na którym czeka na graczy; 0 = nie czeka.</summary>
    public int Port =>
        (listener?.LocalEndPoint as IPEndPoint)?.Port ?? 0;

    /// <summary>
    /// Adres tego komputera w jego sieci, do podania innym. Z internetu
    /// trzeba podać adres routera, który przepuszcza ten port.
    /// </summary>
    public string Invitation
    {
        get
        {
            string port =
                Port == Protocol.DefaultPort ? "" : $":{Port}";
            try
            {
                // UDP niczego tu nie wysyła, tylko wybiera kartę sieciową,
                // którą szedłby ruch na zewnątrz. Adres jest z puli
                // przeznaczonej do dokumentacji.
                using var probe = new Socket(
                    AddressFamily.InterNetwork, SocketType.Dgram,
                    ProtocolType.Udp);
                probe.Connect(IPAddress.Parse("192.0.2.1"), 9);
                return ((IPEndPoint)probe.LocalEndPoint!).Address + port;
            }
            catch (SocketException)
            {
                return "127.0.0.1" + port;
            }
        }
    }

    /// <inheritdoc/>
    public override int Wish
    {
        get => own?.Warp ?? 1;
        set
        {
            if (own != null) SetWish(own, value);
        }
    }

    /// <summary>Otwiera rozgrywkę dla innych.</summary>
    /// <param name="port">Port TCP; 0 = dowolny wolny.</param>
    /// <param name="onlyThisComputer">Bez wpuszczania sieci.</param>
    /// <exception cref="SocketException">Port jest zajęty.</exception>
    public void Listen(int port, bool onlyThisComputer = false)
    {
        // Przy IPv6 to samo gniazdo przyjmuje też IPv4.
        var opened = new Socket(SocketType.Stream, ProtocolType.Tcp);
        bool six = opened.AddressFamily == AddressFamily.InterNetworkV6;
        IPAddress address = onlyThisComputer
            ? six ? IPAddress.Loopback.MapToIPv6() : IPAddress.Loopback
            : six ? IPAddress.IPv6Any : IPAddress.Any;
        try
        {
            opened.Bind(new IPEndPoint(address, port));
            opened.Listen();
        }
        catch
        {
            opened.Dispose();
            throw;
        }
        opened.Blocking = false;
        listener = opened;
    }

    /// <inheritdoc/>
    public override void Steer(in CraftInput input)
    {
        if (own is { WantsCraft: false }) own.Input = input.Sanitized();
    }

    /// <inheritdoc/>
    public override void Restart()
    {
        if (own != null) own.WantsCraft = true;
    }

    /// <inheritdoc/>
    public override void Poll()
    {
        Accept();
        GreetWaiting();
        foreach (Seat seat in seats) Hear(seat);
        foreach (Seat gone in seats.FindAll(s => s.Link is { Closed: true }))
            Leave(gone);
        foreach (var (link, _) in refused.FindAll(IsDone)) link.Dispose();
        refused.RemoveAll(IsDone);
    }

    static bool IsDone((Connection Link, long Until) sent) =>
        sent.Link.Closed || Environment.TickCount64 > sent.Until;

    void Accept()
    {
        while (listener != null && listener.Poll(0, SelectMode.SelectRead))
        {
            try
            {
                Socket socket = listener.Accept();
                if (waiting.Count < MaxWaiting)
                    waiting.Add(new(socket, Protocol.LongestFromGuest));
                else
                    socket.Dispose();
            }
            catch (SocketException)
            {
                // Rozłączył się, zanim go przyjęliśmy.
                return;
            }
        }
    }

    void GreetWaiting()
    {
        foreach (Connection link in waiting.ToArray())
        {
            if (link.TryReceive(out byte[] message)) Greet(link, message);
            else if (!link.Closed) continue;
            else link.Dispose();
            waiting.Remove(link);
        }
    }

    void Greet(Connection link, byte[] message)
    {
        try
        {
            BinaryReader reader = Protocol.Open(message, out var kind);
            if (kind != MessageKind.Hello
                || reader.ReadInt32() != Protocol.Version)
            {
                Refuse(link, Refusal.Version);
                return;
            }
            if (reader.ReadString() != World.Content.Fingerprint)
            {
                Refuse(link, Refusal.Mods);
                return;
            }
            string name = Protocol.CleanName(reader.ReadString());
            Loadout loadout = Loadout.Read(reader);
            if (!loadout.ExistsIn(World)) Refuse(link, Refusal.Choice);
            else if (seats.Count >= MaxPlayers) Refuse(link, Refusal.Full);
            else seats.Add(new(link, name, loadout));
        }
        catch (Exception e) when (Protocol.IsBadData(e))
        {
            link.Dispose();
        }
    }

    void Refuse(Connection link, Refusal reason)
    {
        const long farewell = 2000;     // ms
        link.Send(Protocol.Message(
            MessageKind.Refused, writer => writer.Write((byte)reason)));
        refused.Add((link, Environment.TickCount64 + farewell));
    }

    void Hear(Seat seat)
    {
        // Limit, żeby zalew wiadomości nie zatrzymał gry pozostałym.
        const int mostPerFrame = 64;
        if (seat.Link is not { } link) return;
        link.Flush();
        try
        {
            for (int i = 0; i < mostPerFrame; i++)
            {
                if (!link.TryReceive(out byte[] message)) return;
                Handle(seat, message);
            }
        }
        catch (Exception e) when (Protocol.IsBadData(e))
        {
            link.Dispose();
        }
    }

    void Handle(Seat seat, byte[] message)
    {
        BinaryReader reader = Protocol.Open(message, out var kind);
        switch (kind)
        {
            case MessageKind.Steer:
                // Sterowanie mogło być jeszcze dla poprzedniej rakiety.
                bool current = reader.ReadInt32() == seat.CraftId;
                CraftInput input = CraftInput.Read(reader);
                if (current && !seat.WantsCraft) seat.Input = input;
                break;
            case MessageKind.Wish:
                SetWish(seat, reader.ReadInt32());
                break;
            case MessageKind.Restart:
                seat.WantsCraft = true;
                break;
            default:
                throw new InvalidDataException("nieznana wiadomość");
        }
    }

    void SetWish(Seat seat, int warp)
    {
        seat.Warp = Math.Clamp(warp, 1, World.MaxWarp);
        rosterChanged = true;
    }

    void Leave(Seat seat)
    {
        seat.Link!.Dispose();
        seats.Remove(seat);
        if (seat.CraftId != 0) abandoned.Add(seat.CraftId);
        rosterChanged = true;
    }

    /// <inheritdoc/>
    public override bool Step()
    {
        // Serwer bez graczy nie ma dla kogo liczyć.
        if (seats.Count == 0 && abandoned.Count == 0) return false;
        int warp = seats.Select(seat => seat.Warp).DefaultIfEmpty(1).Min();
        byte[] turn = Gather(warp);
        Turn.Play(World, turn);
        if (World.Warp < warp)
        {
            // Świat sam zwolnił, więc dawne życzenia już nie obowiązują.
            foreach (Seat seat in seats) SetWish(seat, World.Warp);
        }
        if (rosterChanged) UpdateRoster();
        if (listener != null) Tell(turn);
        rosterChanged = false;
        return true;
    }

    byte[] Gather(int warp)
    {
        var turn = new Turn();
        foreach (int craft in abandoned) turn.Remove(craft);
        abandoned.Clear();
        foreach (Seat seat in seats)
        {
            if (seat.WantsCraft && World.Ticks - seat.LastSpawn > RestartPause)
                Spawn(turn, seat);
            else if (World.Find(seat.CraftId) is { } craft
                && craft.Input != seat.Input)
                turn.Steer(seat.CraftId, seat.Input);
        }
        if (warp != World.Warp) turn.Warp(warp);
        return turn.Finish();
    }

    void Spawn(Turn turn, Seat seat)
    {
        if (seat.CraftId != 0) turn.Remove(seat.CraftId);
        seat.CraftId = nextCraft++;
        seat.Input = default;
        seat.WantsCraft = false;
        seat.LastSpawn = World.Ticks;
        turn.Spawn(seat.CraftId, seat.Loadout);
        if (seat == own) ShipId = seat.CraftId;
        rosterChanged = true;
    }

    void UpdateRoster() => Players =
    [
        .. seats.Select(seat =>
            new Player(seat.CraftId, seat.Name, seat.Warp)),
    ];

    // Nowy gracz dostaje świat już po tym takcie, a reszta sam takt.
    void Tell(byte[] turn)
    {
        bool newcomers = seats.Exists(seat => !seat.Joined);
        bool everyone = World.Ticks % StateEvery == 0;
        byte[] state = newcomers || everyone
            ? Protocol.Message(
                MessageKind.State, writer => writer.Write(World.Save()))
            : [];
        foreach (Seat seat in seats)
        {
            if (seat.Link is not { } link) continue;
            if (seat.Joined) link.Send(turn);
            if (!seat.Joined || everyone) link.Send(state);
            if (!seat.Joined || rosterChanged) link.Send(Roster(seat));
            seat.Joined = true;
        }
    }

    byte[] Roster(Seat reader) => Protocol.Message(
        MessageKind.Roster,
        writer =>
        {
            writer.Write((byte)Forecast);
            writer.Write(WeatherSince);
            writer.Write(reader.CraftId);
            writer.Write(Players.Count);
            foreach (Player player in Players)
            {
                writer.Write(player.CraftId);
                writer.Write(player.Name);
                writer.Write(player.Warp);
            }
        });

    /// <inheritdoc/>
    public override void Dispose()
    {
        listener?.Dispose();
        foreach (Connection link in waiting) link.Dispose();
        foreach (var (link, _) in refused) link.Dispose();
        foreach (Seat seat in seats) seat.Link?.Dispose();
    }
}
