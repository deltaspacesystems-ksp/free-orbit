using System.Runtime.InteropServices;
using Kosmos.Sound;

namespace Kosmos.Linux;

/// <summary>
/// Dźwięk przez ALSA; na nowych systemach przejmuje go PipeWire.
/// </summary>
sealed unsafe class AlsaSpeaker : ISpeaker
{
    const string Library = "libasound.so.2";
    const int Playback = 0, Signed16 = 2, Interleaved = 3;
    const uint Latency = 140_000;       // µs

    readonly nint device;

    public AlsaSpeaker()
    {
        nint opened;
        fixed (byte* name = "default\0"u8)
            if (snd_pcm_open(&opened, name, Playback, 0) < 0)
                throw new IOException("No speaker.");
        device = opened;
        if (snd_pcm_set_params(
            device, Signed16, Interleaved, 2, Track.Rate, 1, Latency) < 0)
        {
            snd_pcm_close(device);
            throw new IOException(
                "The speaker does not support this sound format.");
        }
    }

    public void Play(ReadOnlySpan<short> samples)
    {
        fixed (short* first = samples)
        {
            nint left = samples.Length / 2;
            short* at = first;
            while (left > 0)
            {
                nint played = snd_pcm_writei(device, at, (nuint)left);
                // Zwykle to spóźniona dostawa i wystarczy zacząć od nowa.
                if (played < 0)
                {
                    if (snd_pcm_recover(device, (int)played, 1) < 0)
                        throw new IOException("The speaker is gone.");
                    continue;
                }
                left -= played;
                at += 2 * played;
            }
        }
    }

    public void Dispose() => snd_pcm_close(device);

    [DllImport(Library)]
    static extern int snd_pcm_open(
        nint* device, byte* name, int direction, int mode);

    [DllImport(Library)]
    static extern int snd_pcm_set_params(
        nint device, int format, int access, uint channels, uint rate,
        int resample, uint latency);

    [DllImport(Library)]
    static extern nint snd_pcm_writei(nint device, short* data, nuint frames);

    [DllImport(Library)]
    static extern int snd_pcm_recover(nint device, int error, int silent);

    [DllImport(Library)]
    static extern int snd_pcm_close(nint device);
}
