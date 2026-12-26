namespace Kosmos.Sound;

/// <summary>
/// Huk silników liczony na żywo, bez nagrań: szum strumienia wokół
/// częstotliwości zależnej od dyszy, pomruk pod nim i trzaski fal
/// uderzeniowych. <see cref="Tone"/> ustawia gra, a próbki liczy wątek
/// dźwięku.
/// </summary>
sealed class EngineSound
{
    const float Settle = 0.08f;         // s, tak szybko zmienia się głos
    const float Loudness = 0.55f;       // przy głośności 1
    const float MostCracks = 70;        // na sekundę

    // Oboje uszu słyszy trochę inny szum, więc dźwięk ma szerokość.
    readonly Ear left = new(0x1234_5678), right = new(0x9ABC_DEF1);
    volatile EngineTone tone = EngineTone.Silent;
    volatile float volume = 1;
    float level, pitch = 200, bright = 1000, crackle;

    /// <summary>Jak silniki mają teraz brzmieć.</summary>
    public EngineTone Tone
    {
        get => tone;
        set => tone = value;
    }

    /// <summary>Głośność od 0 do 1.</summary>
    public float Volume
    {
        get => volume;
        set => volume = Math.Clamp(value, 0, 1);
    }

    /// <summary>Dokłada huk do próbek.</summary>
    /// <param name="samples">Pary lewa, prawa.</param>
    public void AddTo(Span<float> samples)
    {
        EngineTone wanted = tone;
        float target = wanted.Level * volume * Loudness;
        if (target <= 0 && level < 1e-4f)
        {
            level = 0;
            return;
        }
        float step = 1 - MathF.Exp(
            -samples.Length / (2f * Track.Rate * Settle));
        float from = level;
        level += (target - level) * step;
        // Cichnący silnik zachowuje swój głos do końca.
        if (wanted.Level > 0)
        {
            pitch += (wanted.Pitch - pitch) * step;
            bright += (wanted.Bright - bright) * step;
            crackle += (wanted.Crackle - crackle) * step;
        }
        left.Tune(pitch, bright, crackle);
        right.Tune(pitch, bright, crackle);
        for (int i = 0; i < samples.Length; i += 2)
        {
            float loud = float.Lerp(from, level, i / (float)samples.Length);
            samples[i] += loud * left.Next();
            samples[i + 1] += loud * right.Next();
        }
    }

    // Filtry jednego kanału.
    sealed class Ear(uint seed)
    {
        uint dice = seed;
        float roarLow, roarBand, deepLow, deepBand;
        float swell = 0.5f, crack, dull, duller;
        float roarTune, deepTune, dullPart, cracking;

        static float Part(float hertz) =>
            1 - MathF.Exp(-MathF.Tau * hertz / Track.Rate);

        public void Tune(float pitch, float bright, float crackle)
        {
            roarTune = 2 * MathF.Sin(MathF.PI * pitch / Track.Rate);
            deepTune = 2 * MathF.Sin(MathF.PI * pitch * 0.35f / Track.Rate);
            dullPart = Part(bright);
            cracking = crackle;
        }

        // Szum od -1 do 1.
        float Noise()
        {
            dice ^= dice << 13;
            dice ^= dice >> 17;
            dice ^= dice << 5;
            return dice / (float)uint.MaxValue * 2 - 1;
        }

        public float Next()
        {
            float noise = Noise();
            // Duże wiry przechodzą kilka razy na sekundę, więc huk faluje.
            swell += (Noise() * 28 - swell) * 0.0012f;
            float gust = Math.Clamp(1 + 0.5f * swell, 0.45f, 1.7f);
            float roar = Band(noise, roarTune, ref roarLow, ref roarBand);
            float deep = Band(noise, deepTune, ref deepLow, ref deepBand);

            // Fala uderzeniowa: nagły skok ciśnienia i szybki powrót.
            crack *= 0.988f;
            float chance = MostCracks * cracking / Track.Rate;
            if ((Noise() + 1) / 2 < chance) crack += 0.5f + 0.5f * Noise();
            float sum = gust * (2.6f * roar + 4.5f * deep + 0.16f * noise)
                + 1.1f * cracking * crack * (0.7f + 0.3f * noise);

            dull += (sum - dull) * dullPart;
            duller += (dull - duller) * dullPart;
            return MathF.Tanh(3 * duller);
        }

        // Filtr pasmowy: przepuszcza okolice jednej częstotliwości.
        static float Band(
            float input, float tune, ref float low, ref float band)
        {
            const float damping = 1.3f;
            low += tune * band;
            band += tune * (input - low - damping * band);
            return band * MathF.Sqrt(tune) * 0.9f;
        }
    }
}
