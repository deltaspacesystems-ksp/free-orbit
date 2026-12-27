using System.Runtime.InteropServices;
using Kosmos.Sound;

namespace Kosmos.Windows;

/// <summary>Dźwięk przez waveOut, który jest w każdym Windowsie.</summary>
sealed unsafe class WaveSpeaker : ISpeaker
{
    const int Buffers = 6;          // razem około 140 ms zapasu
    const uint DefaultDevice = uint.MaxValue, SignalsEvent = 0x50000;
    const uint Done = 1;            // WHDR_DONE
    const int Wait = 1000;          // ms

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct WaveFormat
    {
        public ushort tag, channels;
        public uint samplesPerSecond, bytesPerSecond;
        public ushort bytesPerFrame, bitsPerSample, extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public short* data;
        public uint length, recorded;
        public nuint user;
        public uint flags, loops;
        public nint next, reserved;
    }

    readonly AutoResetEvent finished = new(false);
    readonly Header* headers;
    readonly nint device;
    int turn;

    public WaveSpeaker()
    {
        var format = new WaveFormat
        {
            tag              = 1,       // PCM
            channels         = 2,
            samplesPerSecond = Track.Rate,
            bytesPerSecond   = Track.Rate * 4,
            bytesPerFrame    = 4,
            bitsPerSample    = 16,
        };
        nint opened;
        if (waveOutOpen(
            &opened, DefaultDevice, &format,
            finished.SafeWaitHandle.DangerousGetHandle(), 0,
            SignalsEvent) != 0)
            throw new IOException("No speaker.");
        device = opened;
        const uint bytes = Track.Hop * 4;
        headers = (Header*)NativeMemory.AllocZeroed(
            Buffers, (nuint)sizeof(Header));
        for (int i = 0; i < Buffers; i++)
        {
            headers[i].data = (short*)NativeMemory.AllocZeroed(bytes);
            headers[i].length = bytes;
            waveOutPrepareHeader(device, headers + i, sizeof(Header));
            headers[i].flags |= Done;
        }
    }

    public void Play(ReadOnlySpan<short> samples)
    {
        Header* header = headers + turn;
        turn = (turn + 1) % Buffers;
        while ((Volatile.Read(ref header->flags) & Done) == 0)
            if (!finished.WaitOne(Wait))
                throw new IOException("The speaker stopped playing.");
        samples.CopyTo(new(header->data, Track.Hop * 2));
        header->length = (uint)samples.Length * sizeof(short);
        header->flags &= ~Done;
        if (waveOutWrite(device, header, sizeof(Header)) != 0)
            throw new IOException("The speaker is gone.");
    }

    public void Dispose()
    {
        waveOutReset(device);
        for (int i = 0; i < Buffers; i++)
        {
            waveOutUnprepareHeader(device, headers + i, sizeof(Header));
            NativeMemory.Free(headers[i].data);
        }
        waveOutClose(device);
        NativeMemory.Free(headers);
        finished.Dispose();
    }

    [DllImport("winmm")]
    static extern uint waveOutOpen(
        nint* device, uint number, WaveFormat* format, nint callback,
        nint user, uint flags);

    [DllImport("winmm")]
    static extern uint waveOutPrepareHeader(
        nint device, Header* header, int size);

    [DllImport("winmm")]
    static extern uint waveOutUnprepareHeader(
        nint device, Header* header, int size);

    [DllImport("winmm")]
    static extern uint waveOutWrite(nint device, Header* header, int size);

    [DllImport("winmm")]
    static extern uint waveOutReset(nint device);

    [DllImport("winmm")]
    static extern uint waveOutClose(nint device);
}
