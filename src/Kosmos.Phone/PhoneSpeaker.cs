using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Kosmos.Sound;

namespace Kosmos.Phone;

/// <summary>Dźwięk przez AudioQueue, najprostszy głośnik iOS-a.</summary>
sealed unsafe class PhoneSpeaker : ISpeaker
{
    const int Buffers = 6;          // razem około 140 ms zapasu
    const uint BufferBytes = Track.Hop * 4;
    const uint LinearPcm = 0x6C70636D;          // 'lpcm'
    const uint SignedPacked = 0x4 | 0x8;
    const int Wait = 500;           // ms

    [StructLayout(LayoutKind.Sequential)]
    struct Format
    {
        public double rate;
        public uint kind, flags, bytesPerPacket, framesPerPacket;
        public uint bytesPerFrame, channels, bits, reserved;
    }

    // Początek AudioQueueBuffer; dalszych pól nie używamy.
    [StructLayout(LayoutKind.Sequential)]
    struct Buffer
    {
        public uint capacity;
        public short* data;
        public uint length;
    }

    readonly SemaphoreSlim free = new(Buffers);
    readonly Buffer*[] buffers = new Buffer*[Buffers];
    readonly GCHandle self;
    readonly nint queue;
    int turn;
    bool started;
    volatile bool disposed;

    public PhoneSpeaker()
    {
        self = GCHandle.Alloc(this);
        var format = new Format
        {
            rate            = Track.Rate,
            kind            = LinearPcm,
            flags           = SignedPacked,
            bytesPerPacket  = 4,
            framesPerPacket = 1,
            bytesPerFrame   = 4,
            channels        = 2,
            bits            = 16,
        };
        nint created;
        Check(AudioQueueNewOutput(
            &format, &Played, GCHandle.ToIntPtr(self), 0, 0, 0, &created));
        queue = created;
        for (int i = 0; i < Buffers; i++)
        {
            Buffer* buffer;
            Check(AudioQueueAllocateBuffer(queue, BufferBytes, &buffer));
            buffers[i] = buffer;
        }
    }

    static void Check(int result)
    {
        if (result != 0)
            throw new IOException($"Nie ma głośnika, błąd {result}.");
    }

    // Kolejka oddaje bufory w tej samej kolejności, w jakiej je dostała.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Played(nint user, nint queue, Buffer* buffer) =>
        ((PhoneSpeaker)GCHandle.FromIntPtr(user).Target!).free.Release();

    public void Play(ReadOnlySpan<short> samples)
    {
        // Rozmowa telefoniczna zatrzymuje dźwięk; po niej trzeba ruszyć
        // jeszcze raz.
        while (!free.Wait(Wait))
        {
            if (disposed) return;
            AudioQueueStart(queue, null);
        }
        Buffer* buffer = buffers[turn];
        turn = (turn + 1) % Buffers;
        samples.CopyTo(new(buffer->data, Track.Hop * 2));
        buffer->length = (uint)samples.Length * sizeof(short);
        Check(AudioQueueEnqueueBuffer(queue, buffer, 0, null));
        // Kolejka ruszona na pusto potrafi milczeć, więc najpierw zapas.
        if (started || turn != 0) return;
        started = true;
        Check(AudioQueueStart(queue, null));
    }

    public void Dispose()
    {
        disposed = true;
        AudioQueueDispose(queue, 1);
        self.Free();
    }

    [DllImport("AudioToolbox")]
    static extern int AudioQueueNewOutput(
        Format* format,
        delegate* unmanaged[Cdecl]<nint, nint, Buffer*, void> played,
        nint user, nint runLoop, nint mode, uint flags, nint* queue);

    [DllImport("AudioToolbox")]
    static extern int AudioQueueAllocateBuffer(
        nint queue, uint bytes, Buffer** buffer);

    [DllImport("AudioToolbox")]
    static extern int AudioQueueStart(nint queue, void* time);

    [DllImport("AudioToolbox")]
    static extern int AudioQueueEnqueueBuffer(
        nint queue, Buffer* buffer, uint packets, void* descriptions);

    [DllImport("AudioToolbox")]
    static extern int AudioQueueDispose(nint queue, byte immediately);
}
