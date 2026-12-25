using System.Buffers.Binary;
using System.Net.Sockets;

namespace Kosmos.Network;

/// <summary>
/// Połączenie TCP z jednym komputerem: całe wiadomości zamiast strumienia
/// bajtów. Nigdy nie czeka, więc gra obsługuje je między klatkami, bez
/// osobnych wątków.
/// </summary>
sealed class Connection : IDisposable
{
    // Długość wiadomości przed jej treścią, bajty.
    const int HeaderSize = sizeof(int);

    // Kto nie nadąża odbierać tylu bajtów, ten jest rozłączany.
    const int MostUnsent = 1 << 20;

    // Po takiej ciszy uznajemy, że drugiej strony już nie ma.
    const long LongestSilence = 15_000;     // ms

    readonly Socket socket;
    readonly byte[] received;
    int receivedCount;
    byte[] unsent = new byte[4096];
    int unsentCount;
    long lastHeard = Environment.TickCount64;
    bool closed;

    /// <summary>Przejmuje połączone już gniazdo.</summary>
    /// <param name="socket">Gniazdo; zamknie je Dispose.</param>
    /// <param name="longest">
    /// Najdłuższa wiadomość, jaką wolno przysłać, bajty. Dłuższa kończy
    /// połączenie.
    /// </param>
    public Connection(Socket socket, int longest)
    {
        this.socket = socket;
        socket.Blocking = false;
        // Takty są małe i pilne, więc nie wolno ich zbierać w większe paczki.
        socket.NoDelay = true;
        received = new byte[HeaderSize + longest];
    }

    /// <summary>Czy połączenie się skończyło.</summary>
    public bool Closed =>
        closed || Environment.TickCount64 - lastHeard > LongestSilence;

    /// <summary>Wysyła wiadomość teraz albo przy następnej okazji.</summary>
    public void Send(ReadOnlySpan<byte> message)
    {
        int needed = unsentCount + HeaderSize + message.Length;
        if (closed || needed > MostUnsent)
        {
            closed = true;
            return;
        }
        if (needed > unsent.Length)
            Array.Resize(ref unsent, Math.Max(needed, 2 * unsent.Length));
        BinaryPrimitives.WriteInt32LittleEndian(
            unsent.AsSpan(unsentCount), message.Length);
        message.CopyTo(unsent.AsSpan(unsentCount + HeaderSize));
        unsentCount = needed;
        Flush();
    }

    /// <summary>Wysyła to, co wcześniej się nie zmieściło.</summary>
    public void Flush()
    {
        int sent = 0;
        while (!closed && sent < unsentCount)
        {
            int part = socket.Send(
                unsent.AsSpan(sent, unsentCount - sent),
                SocketFlags.None, out SocketError error);
            if (error == SocketError.WouldBlock) break;
            closed = error != SocketError.Success;
            sent += part;
        }
        unsent.AsSpan(sent, unsentCount - sent).CopyTo(unsent);
        unsentCount -= sent;
    }

    /// <summary>Wyjmuje następną całą wiadomość, jeśli już przyszła.</summary>
    public bool TryReceive(out byte[] message)
    {
        message = [];
        if (!HasWhole(out int length))
        {
            if (!closed) Fill();
            if (!HasWhole(out length)) return false;
        }
        int end = HeaderSize + length;
        message = received[HeaderSize..end];
        received.AsSpan(end, receivedCount - end).CopyTo(received);
        receivedCount -= end;
        return true;
    }

    bool HasWhole(out int length)
    {
        length = 0;
        if (receivedCount < HeaderSize) return false;
        length = BinaryPrimitives.ReadInt32LittleEndian(received);
        if (length > 0 && length <= received.Length - HeaderSize)
            return receivedCount >= HeaderSize + length;
        closed = true;
        return false;
    }

    void Fill()
    {
        int count = socket.Receive(
            received.AsSpan(receivedCount), SocketFlags.None,
            out SocketError error);
        if (error == SocketError.WouldBlock) return;
        // Zero bajtów bez błędu znaczy, że druga strona się rozłączyła.
        closed = error != SocketError.Success || count == 0;
        receivedCount += count;
        lastHeard = Environment.TickCount64;
    }

    public void Dispose()
    {
        closed = true;
        socket.Dispose();
    }
}
