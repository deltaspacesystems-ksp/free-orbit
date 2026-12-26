namespace Kosmos.Sound;

/// <summary>
/// Gra utwory jeden po drugim, w losowej kolejności i z przerwami, na
/// osobnym wątku. Bez głośnika albo utworów po prostu jest cicho.
/// </summary>
public sealed class Music : IDisposable
{
    const float QuietAfter = 0.4f;      // s, tyle trwa ściszanie
    const int LongestPause = 40;        // s ciszy między utworami

    readonly Track[] tracks;
    readonly Thread? thread;
    volatile bool stopping, skipping;
    volatile float volume = 0.5f;
    volatile Track? playing;

    /// <summary>Utwór, który właśnie gra; brak = przerwa.</summary>
    public Track? Playing => playing;

    /// <summary>Dlaczego jest cicho; brak = głośnik działa.</summary>
    public string? Trouble { get; private set; }

    /// <summary>Wszystkie utwory, na listę autorów.</summary>
    public IReadOnlyList<Track> Tracks => tracks;

    /// <summary>Głośność od 0 do 1.</summary>
    public float Volume
    {
        get => volume;
        set => volume = Math.Clamp(value, 0, 1);
    }

    /// <summary>Zaczyna grać.</summary>
    /// <param name="tracks">Utwory z modów.</param>
    /// <param name="openSpeaker">
    /// Otwiera głośnik; null albo wyjątek oznacza komputer bez dźwięku.
    /// </param>
    public Music(IEnumerable<Track> tracks, Func<ISpeaker?>? openSpeaker)
    {
        this.tracks = [.. tracks];
        if (this.tracks.Length == 0 || openSpeaker == null) return;
        thread = new(() => Run(openSpeaker))
        {
            IsBackground = true, Name = "Muzyka",
            Priority = ThreadPriority.AboveNormal,
        };
        thread.Start();
    }

    /// <summary>Kończy ten utwór i zaczyna następny.</summary>
    public void Skip() => skipping = true;

    void Run(Func<ISpeaker?> openSpeaker)
    {
        try
        {
            using ISpeaker? speaker = openSpeaker();
            if (speaker == null) return;
            var dice = new Random();
            Track? last = null;
            while (!stopping)
            {
                Track next = tracks[dice.Next(tracks.Length)];
                if (next == last && tracks.Length > 1) continue;
                last = next;
                PlayWhole(next, speaker);
                Rest(dice.Next(LongestPause / 4, LongestPause), speaker);
            }
        }
        // Wyjęte słuchawki albo zajęty głośnik nie mogą zepsuć lotu.
        catch (Exception e) when (e is IOException
            or UnauthorizedAccessException or DllNotFoundException
            or EntryPointNotFoundException)
        {
            playing = null;
            Trouble = e.Message;
        }
    }

    void PlayWhole(Track track, ISpeaker speaker)
    {
        const float change = Track.Hop / (Track.Rate * QuietAfter);
        track.Rewind();
        playing = track;
        skipping = false;
        float loud = 0;
        Span<float> samples = stackalloc float[2 * Track.Hop];
        Span<short> ready = stackalloc short[2 * Track.Hop];
        while (!stopping && track.Read(samples))
        {
            // Głośność płynie przez całe okno, bo skok byłby trzaskiem.
            float from = loud, target = skipping ? 0 : volume;
            loud += Math.Clamp(target - loud, -change, change);
            for (int i = 0; i < ready.Length; i++)
            {
                float now = float.Lerp(from, loud, (i / 2) / (float)Track.Hop);
                ready[i] = (short)(Math.Clamp(samples[i] * now, -1, 1)
                    * short.MaxValue);
            }
            speaker.Play(ready);
            if (skipping && loud <= 0) break;
        }
        playing = null;
        track.Close();
    }

    void Rest(int seconds, ISpeaker speaker)
    {
        Span<short> silence = stackalloc short[2 * Track.Hop];
        silence.Clear();
        int windows = skipping ? 0 : seconds * Track.Rate / Track.Hop;
        skipping = false;
        for (int i = 0; i < windows && !stopping && !skipping; i++)
            speaker.Play(silence);
    }

    /// <summary>Ucisza i czeka, aż głośnik się zamknie.</summary>
    public void Dispose()
    {
        stopping = true;
        thread?.Join(TimeSpan.FromSeconds(1));
    }
}
