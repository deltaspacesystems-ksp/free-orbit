namespace Kosmos;

/// <summary>
/// Pogoda wokół platformy startowej, od najlepszej do najgorszej. Numery jak
/// stałe w <c>clouds.glsl</c>. Dalej niż 140 km rządzą fronty i pasy pogody.
/// </summary>
enum Forecast
{
    /// <summary>Czyste niebo.</summary>
    Clear = 1,

    /// <summary>Kłębiaste chmury pięknej pogody.</summary>
    Cumulus,

    /// <summary>Średnie piętro: ławice drobnych baranków.</summary>
    Flocks,

    /// <summary>Wypiętrzone kłęby, wysokie na kilka kilometrów.</summary>
    Towers,

    /// <summary>Niska warstwa z przerwami.</summary>
    Sheets,

    /// <summary>Gruba warstwa i ciągły deszcz.</summary>
    Rain,

    /// <summary>Chmury burzowe z kowadłami, ulewa i pioruny.</summary>
    Storm,
}

/// <summary>
/// Pogoda zmienia się sama: trzyma się kilka minut, a potem płynnie
/// przechodzi w inną. Zależy tylko od wyboru i czasu, więc w grze w sieci
/// każdy widzi tę samą.
/// </summary>
static class ChangingWeather
{
    // Jak długo trwa jedna pogoda razem z przejściem do następnej, s.
    const double Spell = 360;

    // Od tej części okresu zaczyna się przejście.
    const double Turning = 0.5;

    /// <summary>
    /// Pogoda po podanym czasie: numer z <see cref="Forecast"/>, a ułamek
    /// to przejście do następnego.
    /// </summary>
    /// <param name="first">Pogoda na początku.</param>
    /// <param name="seconds">Czas od początku.</param>
    public static float At(Forecast first, double seconds)
    {
        double spells = Math.Max(seconds, 0) / Spell;
        long number = (long)spells;
        double turned = Math.Max(spells - number - Turning, 0) / (1 - Turning);
        double smooth = turned * turned * (3 - 2 * turned);
        return (float)double.Lerp(
            Target(first, number), Target(first, number + 1), smooth);
    }

    static int Target(Forecast first, long number)
    {
        if (number == 0) return (int)first;
        // Mieszanie bitów SplitMix64: to samo na każdym komputerze.
        ulong mixed = (ulong)number * 0x9E3779B97F4A7C15 + (ulong)first;
        mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9;
        mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EB;
        mixed ^= mixed >> 31;
        return (int)Forecast.Clear + (int)(mixed % (int)Forecast.Storm);
    }
}
