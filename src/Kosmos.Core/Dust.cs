namespace Kosmos;

/// <summary>
/// Pył albo mgła zawieszone w całym powietrzu: Mars, Tytan. Ziarna
/// pochłaniają część światła, a błękit rozpraszają prawie prosto przed
/// siebie, więc niebo jest rude, a zachód słońca niebieski.
/// </summary>
public sealed record Dust
{
    /// <summary>Jaką część światła każdej barwy ziarna oddają.</summary>
    public required Color Color { get; init; }

    /// <summary>
    /// Grubość optyczna całego powietrza w pionie: 1 osłabia słońce
    /// w zenicie e razy.
    /// </summary>
    public required float Depth { get; init; }

    /// <summary>Burze obejmujące całą planetę; brak = nie ma ich.</summary>
    public DustStorms? Storms { get; init; }

    /// <summary>Grubość optyczna, gdy burza ma siłę storm, 0..1.</summary>
    public float DepthIn(float storm) => Storms is { } storms
        ? float.Lerp(Depth, storms.Depth, storm)
        : Depth;
}

/// <summary>
/// Kiedy wybuchają burze pyłowe. Zależą tylko od czasu świata, więc w grze
/// w sieci każdy widzi tę samą.
/// </summary>
public sealed record DustStorms
{
    // Doby ziemskie: narastanie, pełnia i to, w ile pył opada e razy.
    const double Rising = 20, Full = 45, Settling = 40;

    /// <summary>Grubość optyczna w pełni burzy.</summary>
    public required float Depth { get; init; }

    /// <summary>Średnio raz na tyle lat tej planety, od 1.</summary>
    public required double Every { get; init; }

    /// <summary>Rok tej planety, s.</summary>
    public required double Year { get; init; }

    /// <summary>
    /// Jaka część roku mija od początku świata do pory burz, 0..1.
    /// </summary>
    public required double Season { get; init; }

    /// <summary>Siła burzy w podanym czasie świata, 0..1.</summary>
    public float At(double time)
    {
        double years = time / Year - Season;
        double number = Math.Floor(years);
        if (Luck((long)number) >= 1 / Every) return 0;
        double days = (years - number) * Year / 86400;
        double risen = Math.Min(days / Rising, 1);
        return (float)(risen * risen * (3 - 2 * risen)
            * Portable.Exp(-Math.Max(days - Full, 0) / Settling));
    }

    // Mieszanie bitów SplitMix64: to samo na każdym komputerze.
    static double Luck(long number)
    {
        ulong mixed = (ulong)number * 0x9E3779B97F4A7C15 + 0x5DEECE66D;
        mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9;
        mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EB;
        mixed ^= mixed >> 31;
        return mixed / (double)ulong.MaxValue;
    }
}
