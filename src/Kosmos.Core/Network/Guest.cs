using System.Net.Sockets;

namespace Kosmos.Network;

/// <summary>
/// Gość w cudzej rozgrywce. Liczy ten sam świat z poleceń gospodarza, a co
/// parę sekund porównuje go z jego migawką i w razie różnicy poprawia.
/// </summary>
sealed class Guest : Session
{
    const long LongestConnecting = 10_000;      // ms

    // Sterowanie bez zmian i tak idzie co tyle ms, żeby gospodarz wiedział,
    // że gość jeszcze jest.
    const long SteerEvery = 1000;

    // Tyle taktów w zapasie wygładza nierówną sieć.
    const int Reserve = 2;

    readonly Content content;
    readonly byte[] hello;
    readonly Task<Socket> connecting;
    readonly long started = Environment.TickCount64;
    readonly Queue<byte[]> inbox = new();
    Connection? link;
    int turnsWaiting, wish = 1;
    CraftInput lastSteer;
    int steered;                        // statek, dla którego to było
    long steeredAt;

    /// <summary>Zaczyna łączenie; postęp robi <see cref="Poll"/>.</summary>
    /// <param name="content">Mody; muszą być te same co u gospodarza.</param>
    /// <param name="address">Adres, z portem po dwukropku albo bez.</param>
    /// <param name="name">Imię gracza.</param>
    /// <param name="loadout">Rakieta i miejsce startu.</param>
    public Guest(
        Content content, string address, string name, Loadout loadout)
    {
        this.content = content;
        hello = Protocol.Message(
            MessageKind.Hello,
            writer =>
            {
                writer.Write(Protocol.Version);
                writer.Write(content.Fingerprint);
                writer.Write(Protocol.CleanName(name));
                loadout.Write(writer);
            });
        (string host, int port) = SplitAddress(address);
        connecting = Connect(host, port);
    }

    /// <summary>
    /// Dzieli "komputer:port". Sam adres IPv6 ma wiele dwukropków, więc
    /// z portem trzeba go podać w nawiasach: "[::1]:24680".
    /// </summary>
    internal static (string Host, int Port) SplitAddress(string address)
    {
        address = address.Trim();
        int colon = address.LastIndexOf(':');
        ushort port = 0;
        bool hasPort = colon > 0
            && (address.IndexOf(':') == colon || address[colon - 1] == ']')
            && ushort.TryParse(address.AsSpan(colon + 1), out port);
        return hasPort
            ? (address[..colon].Trim('[', ']'), port)
            : (address.Trim('[', ']'), Protocol.DefaultPort);
    }

    static async Task<Socket> Connect(string host, int port)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(host, port);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Czy jest już świat i własny statek.</summary>
    public bool Ready => Ended == null && ShipId != 0;

    /// <summary>Ile razy migawka różniła się od świata gościa.</summary>
    public int Corrections { get; private set; }

    /// <inheritdoc/>
    public override bool Shared => true;

    /// <inheritdoc/>
    public override double Pace => turnsWaiting == 0
        ? 0.95
        : Math.Min(1 + 0.04 * Math.Max(turnsWaiting - Reserve, 0), 20);

    /// <inheritdoc/>
    public override int Wish
    {
        get => wish;
        set
        {
            wish = value;
            link?.Send(Protocol.Message(
                MessageKind.Wish, writer => writer.Write(value)));
        }
    }

    /// <inheritdoc/>
    public override void Steer(in CraftInput input)
    {
        long now = Environment.TickCount64;
        CraftInput wanted = input.Sanitized();
        if (wanted == lastSteer && steered == ShipId
            && now - steeredAt < SteerEvery) return;
        (lastSteer, steered, steeredAt) = (wanted, ShipId, now);
        link?.Send(Protocol.Message(
            MessageKind.Steer,
            writer =>
            {
                writer.Write(ShipId);
                wanted.Write(writer);
            }));
    }

    /// <inheritdoc/>
    public override void Restart() =>
        link?.Send(Protocol.Message(MessageKind.Restart));

    /// <inheritdoc/>
    public override void Poll()
    {
        if (Ended != null) return;
        if (link == null)
        {
            FinishConnecting();
            return;
        }
        link.Flush();
        while (link.TryReceive(out byte[] message))
        {
            if (message[0] == (byte)MessageKind.Turn) turnsWaiting++;
            inbox.Enqueue(message);
        }
        // Najpierw to, co przyszło przed rozłączeniem, bo może być powód.
        Guarded(HandleUntilTurn);
        if (link.Closed && inbox.Count == 0)
            Ended ??= "Connection to the game was lost";
    }

    void FinishConnecting()
    {
        if (connecting.IsCompletedSuccessfully)
        {
            link = new(connecting.Result, Protocol.LongestFromHost);
            link.Send(hello);
        }
        else if (connecting.IsCompleted
            || Environment.TickCount64 - started > LongestConnecting)
        {
            Ended = "Nobody answers at this address";
        }
    }

    /// <inheritdoc/>
    public override bool Step()
    {
        if (Ended != null || turnsWaiting == 0) return false;
        Guarded(() =>
        {
            turnsWaiting--;
            Turn.Play(World, inbox.Dequeue());
            // Migawka po tym takcie dotyczy właśnie jego.
            HandleUntilTurn();
        });
        return Ended == null;
    }

    void Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (Protocol.IsBadData(e))
        {
            Ended = "The host sent damaged data";
        }
    }

    void HandleUntilTurn()
    {
        while (Ended == null && inbox.TryPeek(out byte[]? message))
        {
            BinaryReader reader = Protocol.Open(message, out var kind);
            if (kind == MessageKind.Turn)
            {
                if (World == null)
                    throw new InvalidDataException(
                        "a tick came before the world");
                return;
            }
            inbox.Dequeue();
            switch (kind)
            {
                case MessageKind.State:
                    Compare(message[1..]);
                    break;
                case MessageKind.Roster:
                    ReadRoster(reader);
                    break;
                case MessageKind.Refused:
                    Ended = Explain((Refusal)reader.ReadByte());
                    break;
                default:
                    throw new InvalidDataException("unknown message");
            }
        }
    }

    // Oba światy powinny być równe co do bitu, także na innym systemie. Gdy
    // coś jednak pójdzie nie tak, wygrywa świat gospodarza.
    void Compare(byte[] snapshot)
    {
        if (World != null)
        {
            if (World.Save().AsSpan().SequenceEqual(snapshot)) return;
            Corrections++;
        }
        World = World.Load(content, snapshot);
    }

    void ReadRoster(BinaryReader reader)
    {
        var forecast = (Forecast)reader.ReadByte();
        double since = reader.ReadFinite();
        int ship = reader.ReadInt32();
        int count = reader.ReadInt32();
        if (forecast is < Forecast.Clear or > Forecast.Storm
            || count is < 1 or > Host.MaxPlayers
            || World?.Find(ship) == null)
            throw new InvalidDataException("bad player list");
        var players = new List<Player>(count);
        for (int i = 0; i < count; i++)
            players.Add(new(
                reader.ReadInt32(),
                Protocol.CleanName(reader.ReadString()),
                Math.Clamp(reader.ReadInt32(), 1, World.MaxWarp)));
        (Forecast, WeatherSince, ShipId, Players) =
            (forecast, since, ship, players);
        wish = Math.Max(
            players.Find(player => player.CraftId == ship).Warp, 1);
    }

    static string Explain(Refusal reason) => reason switch
    {
        Refusal.Version => "The host runs another version of the game",
        Refusal.Mods    => "The host has other mods",
        Refusal.Full    => "This game is full",
        _               => "The host does not know this vessel",
    };

    /// <inheritdoc/>
    public override void Dispose()
    {
        Ended ??= "The game has ended";
        link?.Dispose();
        // Gniazdo, które połączy się dopiero po wyjściu, też trzeba zamknąć.
        if (link == null)
            connecting.ContinueWith(task =>
            {
                if (task.IsCompletedSuccessfully) task.Result.Dispose();
                else _ = task.Exception;
            });
    }
}
