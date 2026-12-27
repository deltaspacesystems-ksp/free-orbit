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
    const float LeastEffort = 0.35f;

    // Ponad pełną skalę wolno wejść, dopóki karta ma spory zapas.
    const float Spare = 8;              // ms na klatkę
    const float Finest = 2;

    // Mniejsze zmiany tylko by migały. W górę ostrożniej, bo inaczej skala
    // skakałaby tam i z powrotem.
    const float Tolerance = 0.07f, UpTolerance = 0.15f;
    const int FramesBetweenChanges = 20;

    int framesLeft = FramesBetweenChanges;
    bool kept;

    /// <summary>
    /// Czy wystarczy 30 klatek na sekundę; obraz jest wtedy ostrzejszy.
    /// </summary>
    public bool Relaxed { get; set; }

    /// <summary>
    /// Skala szerokości i wysokości, 0.3 do 2. Od 1 w górę rośnie już tylko
    /// dokładność chmur.
    /// </summary>
    public float Scale { get; private set; } = 0.4f;

    /// <summary>
    /// Udział próbek w chmurach, 0.35 do 1. Spada dopiero, gdy najniższa
    /// skala nie wystarcza.
    /// </summary>
    public float Effort { get; private set; } = 1;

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
        if (Scale <= Lowest * (1 + Tolerance) && Milliseconds > Acceptable)
            Effort = MathF.Max(0.8f * Effort, LeastEffort);
        else if (Effort < 1 && Milliseconds < 0.7f * Acceptable)
        {
            // Najpierw wracają chmury, dopiero potem ostrość.
            Effort = MathF.Min(1.2f * Effort, 1);
            return;
        }

        float fast = ScaleFor(Smooth);
        float wanted = Relaxed
            ? Math.Clamp(ScaleFor(Acceptable), Lowest, 1)
            : fast >= Sharp
            ? Math.Clamp(ScaleFor(Spare), MathF.Min(fast, 1), Finest)
            : Math.Clamp(ScaleFor(Acceptable), Lowest, Sharp);
        float change = wanted / Scale - 1;
        if (change < -Tolerance || change > UpTolerance)
            Scale = float.Lerp(Scale, wanted, 0.5f);
        else if (wanted is 1 or Finest)
            Scale = wanted;
    }

    /// <summary>Ustawia skalę na stałe.</summary>
    /// <param name="scale">Skala, 0.3 do 2.</param>
    public void Keep(float scale)
    {
        Scale = Math.Clamp(scale, Lowest, Finest);
        Effort = 1;
        kept = true;
    }

    /// <summary>Znów dobiera skalę sam.</summary>
    public void Release() => kept = false;

    // Czas rośnie mniej więcej z liczbą pikseli, czyli z kwadratem skali.
    float ScaleFor(float budget) =>
        Scale * MathF.Sqrt(budget / MathF.Max(Milliseconds, 0.1f));
}
