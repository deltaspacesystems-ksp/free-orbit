namespace Kosmos.Sound;

/// <summary>Głośnik jednego systemu operacyjnego.</summary>
public interface ISpeaker : IDisposable
{
    /// <summary>
    /// Oddaje próbki do zagrania i czeka, aż będzie miejsce na następne.
    /// </summary>
    /// <param name="samples">
    /// Pary lewa, prawa; <see cref="Track.Rate"/> par na sekundę.
    /// </param>
    void Play(ReadOnlySpan<short> samples);
}
