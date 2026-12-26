using System.Numerics;

namespace Kosmos;

/// <summary>
/// Symulacja gorącego powietrza za statkiem, który wchodzi w atmosferę.
/// Daje smugi, które widać w śladzie. To tylko obraz: świat o niej nie wie.
/// </summary>
/// <remarks>
/// Ślad to plastry powietrza prostopadłe do lotu. Każdy rodzi się przy
/// kadłubie, a potem oddala się i sam w sobie wiruje, więc wystarczy w nim
/// płaski przepływ nieściśliwy (metoda "2D + czas" dla opływu smukłych ciał).
/// Równania liczy metoda Stama: przesunięcie wzdłuż prądu, a potem
/// usunięcie rozbieżności. Długości są w promieniach kadłuba.
/// </remarks>
// shortcut: cień statku to kapsuła bez skrzydeł; dokładniejszy, gdy rakiety
// będą z części.
sealed class WakeFlow
{
    /// <summary>Punkty wzdłuż cienia kadłuba, w poprzek i plastry.</summary>
    public const int Wide = 128, High = 64, Deep = 72;  // jak w plasma.glsl

    /// <summary>Rozmiar <see cref="Texels"/>, w bajtach.</summary>
    public const int Bytes = Slice * Deep * 4;

    /// <summary>Ile plastrów rodzi się na sekundę.</summary>
    public const double Rate = 24;

    const int Slice = Wide * High;
    const int PressureSteps = 16;
    const float Margin = 3;             // wolne miejsce wokół cienia
    const float Shell = 0.30f;          // grubość gorącej warstwy
    const float Swirl = 0.28f;          // siła zawirowań na krok
    const float Closing = 0.02f;        // jak szybko ślad się zamyka
    const float Hottest = 2;            // tyle żaru to pełny bajt

    // Zaburzenia w chwili narodzin: suma fal, z której biorą się smugi.
    readonly record struct Wave(
        float Across, float Along, float Pace, float Phase);

    // Stan powietrza we wszystkich plastrach.
    sealed class Field
    {
        public readonly float[] Heat = new float[Slice * Deep];
        public readonly float[] SpeedX = new float[Slice * Deep];
        public readonly float[] SpeedY = new float[Slice * Deep];
    }

    // Miejsce na obliczenia jednego wątku.
    sealed class Workspace
    {
        public float[] Pressure = new float[Slice];
        public float[] Smoothed = new float[Slice];
        public readonly float[] Divergence = new float[Slice];
    }

    // Reszta rdzeni zostaje dla gry.
    static readonly ParallelOptions fewCores = new()
    {
        MaxDegreeOfParallelism = Math.Max(Environment.ProcessorCount / 2, 1),
    };

    readonly float[] stream = new float[Slice];
    readonly byte[] shown = new byte[Bytes];
    readonly byte[] next = new byte[Bytes];     // liczony w tle
    readonly Wave[] waves;

    Field now = new(), later = new();
    Task? step;
    float cellX, cellY, straight;       // straight: pół długości cienia
    double age;

    /// <summary>Tworzy spokojne powietrze.</summary>
    public WakeFlow()
    {
        var random = new Random(7);
        waves = [.. Enumerable.Range(0, 24).Select(i => new Wave(
            (0.3f + 3.7f * random.NextSingle()) * (i % 2 == 0 ? 1 : -1),
            0.4f + 2.6f * random.NextSingle(),
            0.8f + 4.5f * random.NextSingle(),
            MathF.Tau * random.NextSingle()))];
        Shape(1);
    }

    /// <summary>
    /// Żar dla karty, cztery bajty na punkt: teraz i krok później, oba
    /// w miejscu, w którym plaster jest teraz. Reszta to zera.
    /// </summary>
    public ReadOnlySpan<byte> Texels => shown;

    /// <summary>Część kroku, która już minęła, 0..1.</summary>
    public float Phase { get; private set; }

    /// <summary>Przesuwa ślad o czas klatki.</summary>
    /// <param name="seconds">Czas, który minął.</param>
    /// <param name="aspect">Długość cienia kadłuba do szerokości.</param>
    /// <returns>True, gdy zmieniły się <see cref="Texels"/>.</returns>
    public bool Advance(double seconds, double aspect)
    {
        Phase += (float)Math.Clamp(seconds * Rate, 0, 1);
        if (Phase < 1) return false;
        // Gdy procesor nie nadąża, ślad chwilę stoi, a gra się nie zacina.
        if (step is { IsCompleted: false })
        {
            Phase = 1;
            return false;
        }
        bool ready = step != null;
        step?.GetAwaiter().GetResult();
        if (ready) next.CopyTo(shown, 0);
        Phase -= 1;
        step = Task.Run(() => Step(aspect));
        return ready;
    }

    /// <summary>Jeden krok: plastry się starzeją i rodzi się nowy.</summary>
    /// <param name="aspect">Długość cienia kadłuba do szerokości.</param>
    public void Step(double aspect)
    {
        Remember(channel: 0);
        Shape((float)aspect);
        // Każdy plaster zależy tylko od siebie sprzed kroku.
        Parallel.For(
            1, Deep, fewCores, () => new Workspace(),
            (slice, _, workspace) =>
            {
                Evolve(slice, workspace);
                return workspace;
            },
            _ => { });
        Begin();
        (now, later) = (later, now);
        age += 1 / Rate;
        Remember(channel: 1);
    }

    /// <summary>Średnia rozbieżność prądu do jego prędkości.</summary>
    public double Leak()
    {
        double leak = 0, speed = 0;
        for (int slice = 1; slice < Deep; slice++)
            for (int y = 1; y < High - 1; y++)
                for (int x = 1; x < Wide - 1; x++)
                {
                    int at = Slice * slice + Wide * y + x;
                    leak += Math.Abs(DivergenceAt(now, at));
                    speed += Math.Abs(now.SpeedX[at]) / cellX
                        + Math.Abs(now.SpeedY[at]) / cellY;
                }
        return speed > 0 ? leak / speed : 0;
    }

    /// <summary>Najmniejszy i największy żar.</summary>
    public (float Least, float Most) HeatRange => 
        (now.Heat.Min(), now.Heat.Max());

    void Shape(float aspect)
    {
        straight = Math.Max(aspect - 1, 0);
        cellX = 2 * (straight + 1 + Margin) / Wide;
        cellY = 2 * (1 + Margin) / High;
    }

    // Stan przed krokiem leży o plaster bliżej niż ten sam gaz po kroku.
    void Remember(int channel)
    {
        for (int slice = 0; slice < Deep; slice++)
        {
            int from = channel == 0 ? slice : Math.Min(slice + 1, Deep - 1);
            for (int i = 0; i < Slice; i++)
                next[4 * (Slice * slice + i) + channel] = (byte)Math.Clamp(
                    now.Heat[Slice * from + i] * (255 / Hottest), 0, 255);
        }
    }

    // Plaster slice staje się o krok starszym plastrem slice - 1.
    void Evolve(int slice, Workspace workspace)
    {
        int to = Slice * slice, from = to - Slice;
        for (int y = 0; y < High; y++)
            for (int x = 0; x < Wide; x++)
            {
                int here = Wide * y + x;
                float backX = x - now.SpeedX[from + here] / cellX;
                float backY = y - now.SpeedY[from + here] / cellY;
                backX = Math.Clamp(backX, 0, Wide - 1.001f);
                backY = Math.Clamp(backY, 0, High - 1.001f);
                int left = (int)backX, low = (int)backY;
                int corner = from + Wide * low + left;
                float partX = backX - left, partY = backY - low;
                int at = to + here;
                later.Heat[at] = Between(now.Heat, corner, partX, partY);
                later.SpeedX[at] = Between(now.SpeedX, corner, partX, partY);
                later.SpeedY[at] = Between(now.SpeedY, corner, partX, partY);
            }
        Project(to, workspace);
    }

    static float Between(float[] field, int corner, float partX, float partY)
    {
        float low = float.Lerp(field[corner], field[corner + 1], partX);
        float high = float.Lerp(
            field[corner + Wide], field[corner + Wide + 1], partX);
        return float.Lerp(low, high, partY);
    }

    float DivergenceAt(Field field, int at) =>
        (field.SpeedX[at + 1] - field.SpeedX[at - 1]) / (2 * cellX)
        + (field.SpeedY[at + Wide] - field.SpeedY[at - Wide]) / (2 * cellY);

    // Ciśnienie wyrównuje prąd tak, że nic nie znika ani nie przybywa.
    void Project(int start, Workspace space)
    {
        Array.Clear(space.Pressure);
        Array.Clear(space.Smoothed);
        for (int y = 1; y < High - 1; y++)
            for (int x = 1; x < Wide - 1; x++)
            {
                int at = Wide * y + x;
                space.Divergence[at] = DivergenceAt(later, start + at);
            }
        for (int i = 0; i < PressureSteps; i++)
        {
            for (int y = 1; y < High - 1; y++) Relax(space, Wide * y);
            (space.Pressure, space.Smoothed) =
                (space.Smoothed, space.Pressure);
        }
        float[] pressure = space.Pressure;
        for (int y = 1; y < High - 1; y++)
            for (int x = 1; x < Wide - 1; x++)
            {
                int at = Wide * y + x;
                later.SpeedX[start + at] -=
                    (pressure[at + 1] - pressure[at - 1]) / (2 * cellX);
                later.SpeedY[start + at] -=
                    (pressure[at + Wide] - pressure[at - Wide]) / (2 * cellY);
            }
    }

    // Jeden wiersz metody Jacobiego, po kilka punktów naraz.
    void Relax(Workspace space, int row)
    {
        float acrossX = 1 / (cellX * cellX), acrossY = 1 / (cellY * cellY);
        float share = 1 / (2 * (acrossX + acrossY));
        ReadOnlySpan<float> old = space.Pressure;
        ReadOnlySpan<float> divergence = space.Divergence;
        Span<float> fresh = space.Smoothed;
        int at = row + 1, end = row + Wide - 1;
        for (; at + Vector<float>.Count <= end; at += Vector<float>.Count)
        {
            var beside = new Vector<float>(old[(at - 1)..])
                + new Vector<float>(old[(at + 1)..]);
            var aside = new Vector<float>(old[(at - Wide)..])
                + new Vector<float>(old[(at + Wide)..]);
            var here = new Vector<float>(divergence[at..]);
            ((beside * acrossX + aside * acrossY - here) * share)
                .CopyTo(fresh[at..]);
        }
        for (; at < end; at++)
            fresh[at] = ((old[at - 1] + old[at + 1]) * acrossX
                + (old[at - Wide] + old[at + Wide]) * acrossY
                - divergence[at]) * share;
    }

    // Nowy plaster: gorąca warstwa wokół cienia kadłuba. Prąd bierze się
    // z funkcji prądu, więc od początku nie ma rozbieżności.
    void Begin()
    {
        for (int y = 0; y < High; y++)
            for (int x = 0; x < Wide; x++)
            {
                float placeX = (x + 0.5f - Wide / 2f) * cellX;
                float placeY = (y + 0.5f - High / 2f) * cellY;
                float beyond = Math.Max(Math.Abs(placeX) - straight, 0);
                float away =
                    MathF.Sqrt(beyond * beyond + placeY * placeY) - 1;
                float near = MathF.Exp(-away * away / (Shell * Shell));
                float wide = MathF.Exp(-away * away / (4 * Shell * Shell));
                float wave = WaveAt(placeX, placeY);
                int at = Wide * y + x;
                // Ostre końce kadłuba grzeją powietrze najmocniej.
                float end = Math.Min(beyond, 1);
                later.Heat[at] = near * (0.7f + 0.8f * end)
                    * Math.Clamp(0.8f + 0.5f * wave, 0, 1.3f);
                stream[at] = wide * (Swirl * wave
                    + Closing * placeX * placeY / (straight + 1));
            }
        for (int y = 1; y < High - 1; y++)
            for (int x = 1; x < Wide - 1; x++)
            {
                int at = Wide * y + x;
                later.SpeedX[at] =
                    (stream[at + Wide] - stream[at - Wide]) / (2 * cellY);
                later.SpeedY[at] =
                    (stream[at - 1] - stream[at + 1]) / (2 * cellX);
            }
    }

    float WaveAt(float x, float y)
    {
        float sum = 0;
        foreach (Wave wave in waves)
            sum += MathF.Sin(
                wave.Across * x + wave.Along * y
                + wave.Pace * (float)age + wave.Phase);
        return sum / MathF.Sqrt(waves.Length / 2f);
    }
}
