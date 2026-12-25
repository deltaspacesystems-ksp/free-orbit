using System.Text.Json.Serialization;

namespace Kosmos;

/// <summary>Rakieta z pliku w <c>rockets/</c>.</summary>
public sealed record Rocket
{
    const double StandardGravity = 9.80665;     // m/s², z definicji Isp

    /// <summary>Nazwa na ekranie.</summary>
    public required string Name { get; init; }

    /// <summary>Masa bez paliwa, kg.</summary>
    public required double DryMass { get; init; }

    /// <summary>Masa pełnych zbiorników, kg.</summary>
    public required double FuelMass { get; init; }

    /// <summary>Pełny ciąg, N.</summary>
    public required double Thrust { get; init; }

    /// <summary>Impuls właściwy, s.</summary>
    public required double Isp { get; init; }

    /// <summary>Współczynnik oporu razy pole przekroju, m².</summary>
    public required double DragArea { get; init; }

    /// <summary>Pole skrzydeł, m²; 0 = bez siły nośnej.</summary>
    public double WingArea { get; init; }

    /// <summary>Temperatura, w której poszycie puszcza, K.</summary>
    // Generator JSON nie zna wartości początkowych, stąd ta w odczycie.
    public double HeatLimit { get => field == 0 ? 1500 : field; init; }

    /// <summary>Wygląd i wymiary.</summary>
    public required RocketLook Look { get; init; }

    /// <summary>Prędkość wylotowa gazów, m/s.</summary>
    [JsonIgnore]
    public double ExhaustVelocity => Isp * StandardGravity;
}

/// <summary>Wymiary i kolory rakiety. Wszystkie długości w metrach.</summary>
public sealed record RocketLook
{
    // Długość dyszy w promieniach kadłuba, jak NOZZLE w rocket.glsl.
    const float NozzleLength = 1.3f;

    /// <summary>Promień kadłuba.</summary>
    public required float Radius { get; init; }

    /// <summary>Długość zbiornika.</summary>
    public required float TankLength { get; init; }

    /// <summary>Długość nosa.</summary>
    public required float NoseLength { get; init; }

    /// <summary>Wysięg stateczników; 0 = bez nich.</summary>
    public required float FinSpan { get; init; }

    /// <summary>Rozpiętość od końca do końca; 0 = bez skrzydeł.</summary>
    public float WingSpan { get; init; }

    /// <summary>Szerokość skrzydła przy kadłubie.</summary>
    public float WingChord { get; init; }

    /// <summary>Kolor kadłuba.</summary>
    public required Color Body { get; init; }

    /// <summary>Kolor nosa i stateczników.</summary>
    public required Color Accent { get; init; }

    /// <summary>Długość całej rakiety.</summary>
    [JsonIgnore]
    public float Length => NozzleLength * Radius + TankLength + NoseLength;
}
