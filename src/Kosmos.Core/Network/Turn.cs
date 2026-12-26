namespace Kosmos.Network;

/// <summary>
/// Polecenia na jeden takt. Gospodarz odtwarza dokładnie te bajty, które
/// wysyła, więc każdy komputer liczy ten sam świat.
/// </summary>
/// <example>
/// <code>
/// var turn = new Turn();
/// turn.Steer(ship.Id, input);
/// byte[] message = turn.Finish();
/// Turn.Play(world, message);          // u gospodarza i u każdego gościa
/// </code>
/// </example>
sealed class Turn
{
    enum Order : byte
    {
        End,
        Steer,
        Spawn,
        Remove,
        Warp,
    }

    readonly MemoryStream stream = new();
    readonly BinaryWriter writer;

    public Turn()
    {
        writer = new(stream);
        writer.Write((byte)MessageKind.Turn);
    }

    /// <summary>Nowe sterowanie statku.</summary>
    public void Steer(int craftId, in CraftInput input)
    {
        writer.Write((byte)Order.Steer);
        writer.Write(craftId);
        input.Write(writer);
    }

    /// <summary>Nowy statek o podanym numerze.</summary>
    public void Spawn(int craftId, in Loadout loadout)
    {
        writer.Write((byte)Order.Spawn);
        writer.Write(craftId);
        loadout.Write(writer);
    }

    /// <summary>Statek znika.</summary>
    public void Remove(int craftId)
    {
        writer.Write((byte)Order.Remove);
        writer.Write(craftId);
    }

    /// <summary>Nowe przyspieszenie czasu.</summary>
    public void Warp(int warp)
    {
        writer.Write((byte)Order.Warp);
        writer.Write(warp);
    }

    /// <summary>Gotowa wiadomość.</summary>
    public byte[] Finish()
    {
        writer.Write((byte)Order.End);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Wykonuje polecenia i przesuwa świat o jeden takt.</summary>
    /// <exception cref="InvalidDataException">
    /// Wiadomość jest uszkodzona.
    /// </exception>
    public static void Play(World world, byte[] message)
    {
        BinaryReader reader = Protocol.Open(message, out _);
        while (true)
        {
            switch ((Order)reader.ReadByte())
            {
                case Order.End:
                    world.Advance();
                    return;
                case Order.Steer:
                    world.Apply(reader.ReadInt32(), CraftInput.Read(reader));
                    break;
                case Order.Spawn:
                    Spawn(world, reader.ReadInt32(), Loadout.Read(reader));
                    break;
                case Order.Remove:
                    world.Remove(reader.ReadInt32());
                    break;
                case Order.Warp:
                    world.Warp = reader.ReadInt32();
                    break;
                default:
                    throw new InvalidDataException("nieznane polecenie");
            }
        }
    }

    static void Spawn(World world, int craftId, in Loadout loadout)
    {
        if (craftId is <= 0 or > World.MostId || world.Find(craftId) != null
            || !loadout.ExistsIn(world))
            throw new InvalidDataException("nie da się postawić statku");
        world.Spawn(
            craftId, loadout.RocketId, loadout.Body, loadout.Site);
    }
}
