namespace Kosmos;

/// <summary>Stan powietrza w jednym miejscu.</summary>
/// <param name="Density">Gęstość, kg/m³.</param>
/// <param name="Pressure">Ciśnienie, Pa.</param>
/// <param name="SoundSpeed">Prędkość dźwięku, m/s.</param>
public readonly record struct Air(
    double Density, double Pressure, double SoundSpeed);

/// <summary>Temperatura powietrza na jednej wysokości.</summary>
public sealed record AirLayer
{
    /// <summary>
    /// Wysokość geopotencjalna, m: poprawiona o to, że ciążenie w górze
    /// słabnie. Tak podają ją tablice; na 10 km różni się o 16 m.
    /// </summary>
    public required double From { get; init; }

    /// <summary>Temperatura, K.</summary>
    public required double Temperature { get; init; }
}

/// <summary>Powietrze: opór, siła nośna i kolor nieba.</summary>
public sealed record Atmosphere
{
    /// <summary>Powyżej tej wysokości w metrach nie ma oporu.</summary>
    public required double Height { get; init; }

    /// <summary>
    /// Co tyle metrów gęstość spada e razy. Gdy są <see cref="Layers"/>,
    /// fizyka liczy z nich, a to zostaje dla koloru nieba: grubość całego
    /// powietrza, gdyby wszędzie było tak gęste jak przy gruncie.
    /// </summary>
    public required double ScaleHeight { get; init; }

    /// <summary>
    /// Temperatura na kolejnych wysokościach, od gruntu; między nimi zmienia
    /// się liniowo. Brak = wszędzie jednakowa, wynikająca z
    /// <see cref="ScaleHeight"/>.
    /// </summary>
    public AirLayer[] Layers { get => field ?? []; init; } = [];

    /// <summary>Gęstość przy gruncie, kg/m³.</summary>
    public required double Density { get; init; }

    /// <summary>
    /// Rozpraszanie czerwieni, zieleni i błękitu, milionowe części 1/m.
    /// </summary>
    public required float[] Scatter { get; init; }

    /// <summary>Zamglenie, milionowe części 1/m.</summary>
    public required float Haze { get; init; }

    /// <summary>
    /// Ozon: 1 to tyle co na Ziemi, 0 to brak. Barwi zmierzch na granatowo.
    /// </summary>
    public float Ozone { get; init; }

    /// <summary>Pył w powietrzu; zastępuje <see cref="Scatter"/>.</summary>
    public Dust? Dust { get; init; }

    /// <summary>Cienka warstwa mgły oderwana od reszty.</summary>
    public Mist? Mist { get; init; }

    /// <summary>Wiatr na równiku, m/s; dodatni wieje na wschód.</summary>
    public double Wind { get; init; }

    const double HeatRatio = 1.4;       // cp/cv powietrza

    // Stała gazowa powietrza, J/(kg K).
    const double GasConstant = 287.053;

    /// <summary>Stan powietrza na wysokości altitude, m.</summary>
    /// <param name="altitude">Wysokość nad poziomem morza, m.</param>
    /// <param name="radius">Promień ciała, m.</param>
    /// <param name="gravity">Ciążenie przy gruncie, m/s².</param>
    internal Air At(double altitude, double radius, double gravity)
    {
        double height = Math.Max(altitude, 0);
        if (Layers.Length == 0)
        {
            // Poniżej zera też: w głębi planety gazowej i kotlinach Marsa.
            double thinner = Density * Portable.Exp(-altitude / ScaleHeight);
            double heat = gravity * ScaleHeight;    // stała gazowa razy T
            return new(
                thinner, thinner * heat, Math.Sqrt(HeatRatio * heat));
        }

        // Każda warstwa dźwiga ciężar tych nad nią, więc ciśnienie liczy się
        // po kolei od gruntu, jak w Atmosferze Wzorcowej z 1976 roku.
        height *= radius / (radius + height);
        double temperature = Layers[0].Temperature;
        double pressure = Density * GasConstant * temperature;
        for (int i = 0; i < Layers.Length && height > Layers[i].From; i++)
        {
            bool last = i == Layers.Length - 1;
            double thick = last ? 0 : Layers[i + 1].From - Layers[i].From;
            double lapse = last
                ? 0
                : (Layers[i + 1].Temperature - Layers[i].Temperature) / thick;
            double climb = height - Layers[i].From;
            if (!last) climb = Math.Min(climb, thick);
            double below = Layers[i].Temperature;
            temperature = below + lapse * climb;
            pressure *= lapse == 0
                ? Portable.Exp(-gravity * climb / (GasConstant * below))
                : Portable.Pow(
                    below / temperature, gravity / (GasConstant * lapse));
        }
        return new(
            pressure / (GasConstant * temperature), pressure,
            Math.Sqrt(HeatRatio * GasConstant * temperature));
    }
}

/// <summary>Mgła wysoko nad resztą, widoczna z kosmosu przy brzegu.</summary>
public sealed record Mist
{
    /// <summary>Wysokość, m.</summary>
    public required float Altitude { get; init; }

    /// <summary>Grubość optyczna w pionie.</summary>
    public required float Depth { get; init; }
}
