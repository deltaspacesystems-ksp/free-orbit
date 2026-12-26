namespace Kosmos.Rendering;

/// <summary>
/// Dobiera rozdzielczość do szybkości karty: słaby laptop rysuje płynnie,
/// a mocny PC nie marnuje czasu, tylko rysuje chmury dokładniej.
/// </summary>
sealed class ResolutionControl
{
    const float Smooth = 14;            // ms na klatkę, mieści się w 60 Hz
    const float Acceptable = 28;        // ms, mieści się w 30 Hz
    const float Sharp = 0.5f;           // poniżej lepiej zwolnić do 30 Hz
    const float Lowest = 0.3f;

    // Ponad pełną skalę wolno wejść, dopóki karta ma spory zapas.
    const float Spare = 8;              // ms na klatkę
    const float Finest = 2;

    const float Tolerance = 0.07f;      // mniejsze zmiany tylko by migały
    const int FramesBetweenChanges = 10;

    int framesLeft = FramesBetweenChanges;
    bool kept;

    /// <summary>
    /// Skala szerokości i wysokości, 0.3 do 2. Od 1 w górę rośnie już tylko
    /// dokładność chmur.
    /// </summary>
    public float Scale { get; private set; } = 0.6f;

    /// <summary>Uśredniony czas pracy karty nad klatką, ms.</summary>
    public float Milliseconds { get; private set; }

    /// <summary>Uwzględnia zmierzony czas jednej klatki.</summary>
    /// <param name="milliseconds">Czas pracy karty, ms.</param>
    public void Measure(float milliseconds)
    {
        Milliseconds = Milliseconds == 0
            ? milliseconds
            : float.Lerp(Milliseconds, milliseconds, 0.2f);
        if (kept || --framesLeft > 0) return;
        framesLeft = FramesBetweenChanges;

        float fast = ScaleFor(Smooth);
        float wanted = fast >= Sharp
            ? Math.Clamp(ScaleFor(Spare), MathF.Min(fast, 1), Finest)
            : Math.Clamp(ScaleFor(Acceptable), Lowest, Sharp);
        if (MathF.Abs(wanted / Scale - 1) > Tolerance)
            Scale = float.Lerp(Scale, wanted, 0.5f);
        else if (wanted is 1 or Finest)
            Scale = wanted;
    }

    /// <summary>Ustawia skalę na stałe.</summary>
    /// <param name="scale">Skala, 0.3 do 2.</param>
    public void Keep(float scale)
    {
        Scale = Math.Clamp(scale, Lowest, Finest);
        kept = true;
    }

    // Czas rośnie mniej więcej z liczbą pikseli, czyli z kwadratem skali.
    float ScaleFor(float budget) =>
        Scale * MathF.Sqrt(budget / MathF.Max(Milliseconds, 0.1f));
}
