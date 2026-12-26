namespace Kosmos;

/// <summary>Co dzieje się w instalacji elektrycznej statku.</summary>
/// <param name="Volts">Napięcie na szynie, V.</param>
/// <param name="Amps">Prąd z akumulatorów, A; ujemny = ładowanie.</param>
/// <param name="Made">Moc źródeł, W.</param>
/// <param name="Used">Moc odbiorników, W.</param>
public readonly record struct Grid(
    double Volts, double Amps, double Made, double Used);

/// <summary>
/// Akumulator litowo-jonowy. Napięcie spada razem z ładunkiem i pod
/// obciążeniem, bo ogniwa mają opór wewnętrzny.
/// </summary>
/// <param name="Capacity">Energia po naładowaniu, J.</param>
/// <param name="Nominal">Napięcie znamionowe, V.</param>
readonly record struct Battery(double Capacity, double Nominal)
{
    // Ogniwo 3,6 V: napięcie bez obciążenia przy danym naładowaniu.
    const double CellNominal = 3.6;
    static readonly (double Share, double Volts)[] cell =
    [
        (0, 3.0), (0.05, 3.3), (0.2, 3.5), (0.5, 3.65), (0.8, 3.95), (1, 4.2),
    ];

    // Przy prądzie, który opróżnia go w godzinę, napięcie spada o tyle.
    const double HourlySag = 0.05;

    const double Hour = 3600;

    /// <summary>Największa moc ładowania: do pełna w godzinę, W.</summary>
    public double FastestCharge => Capacity / Hour;

    /// <summary>Opór wewnętrzny, Ω.</summary>
    public double Ohms => HourlySag * Nominal * Nominal / FastestCharge;

    /// <summary>Napięcie bez obciążenia, V.</summary>
    /// <param name="share">Naładowanie, 0 do 1.</param>
    public double OpenVolts(double share)
    {
        int i = 1;
        while (i < cell.Length - 1 && share > cell[i].Share) i++;
        var (from, low) = cell[i - 1];
        var (to, high) = cell[i];
        double part = Math.Clamp((share - from) / (to - from), 0, 1);
        return Nominal / CellNominal * Portable.Lerp(low, high, part);
    }

    /// <summary>
    /// Prąd, przy którym odda taką moc, A. Z V = E - I·R i P = V·I.
    /// </summary>
    /// <param name="share">Naładowanie, 0 do 1.</param>
    /// <param name="watts">Moc; ujemna = ładowanie.</param>
    public double Current(double share, double watts)
    {
        double open = OpenVolts(share);
        // Więcej niż E²/4R nie odda, choćby go zewrzeć.
        double inside = Math.Max(open * open - 4 * Ohms * watts, 0);
        return (open - Math.Sqrt(inside)) / (2 * Ohms);
    }
}

/// <summary>Światło gwiazdy, które dociera do paneli.</summary>
static class Sunlight
{
    /// <summary>Odległość Ziemi od Słońca, m; dla niej podaje się moc.
    /// </summary>
    public const double EarthDistance = 1.495978707e11;

    // Czyste powietrze przy ciśnieniu ziemskim ma taką grubość optyczną.
    const double AirDepth = 0.3, EarthPressure = 101_325;

    /// <summary>
    /// Kierunek do gwiazdy razy siła jej światła, gdzie 1 to tyle co przy
    /// Ziemi nad powietrzem; zero w cieniu.
    /// </summary>
    /// <param name="system">Ciała.</param>
    /// <param name="place">Miejsce w świecie, m.</param>
    // shortcut: panele czują tylko pierwszą gwiazdę; dodać resztę, gdy
    // ktoś zrobi układ podwójny.
    public static Vector3D At(StarSystem system, Vector3D place)
    {
        int star = Array.FindIndex(system.Bodies, body => body.Light != null);
        if (star < 0) return default;
        Vector3D to = system.State.Positions[star] - place;
        double distance = to.Length, near = EarthDistance / distance;
        Vector3D way = to / distance;
        double strength = near * near;
        for (int i = 0; i < system.Bodies.Length && strength > 0; i++)
        {
            if (i == star) continue;
            Vector3D off = system.State.Positions[i] - place;
            strength *= PastBody(
                system.Bodies[i], off, way,
                system.Bodies[star].Radius / distance);
        }
        return way * strength;
    }

    // Jaka część światła mija ciało: 0 w pełnym cieniu, a w półcieniu
    // tyle, ile tarczy gwiazdy widać. Disk to jej promień w radianach.
    static double PastBody(
        Body body, Vector3D off, Vector3D way, double disk)
    {
        double along = Vector3D.Dot(off, way), away = off.Length;
        double shown = 1;
        if (along > 0 && away > body.Radius)
        {
            double miss = (off - way * along).Length - body.Radius;
            shown = Math.Clamp(0.5 + miss / (2 * disk * along), 0, 1);
        }
        double pressure = body.AirAt(away - body.Radius).Pressure;
        if (pressure == 0) return shown;
        // Im niżej słońce, tym więcej powietrza po drodze. Pod horyzontem
        // zasłania je już samo ciało.
        double rise = -along / away;
        if (rise < -0.1) return 0;
        return shown * Portable.Exp(-AirDepth * pressure / EarthPressure
            / Math.Max(rise, 0.03));
    }
}
