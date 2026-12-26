using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>
/// Orbita chwilowa: taka, po jakiej leciałoby ciało, gdyby przyciągał je
/// tylko jeden środek. Dobra do liczb na ekranie i linii planet. Prawdziwy
/// tor statku liczy <see cref="Trajectory"/>.
/// </summary>
/// <param name="MajorAxis">Od środka elipsy do perycentrum, metry.</param>
/// <param name="MinorAxis">Półoś mała, w stronę ruchu, metry.</param>
/// <param name="SemiMajor">Półoś wielka, metry; ujemna = ucieczka.</param>
/// <param name="Eccentricity">Mimośród: 0 to okrąg.</param>
/// <param name="Anomaly">Anomalia mimośrodowa teraz, radiany.</param>
/// <param name="Mu">G razy masa środka, m³/s².</param>
public readonly record struct Orbit(
    Vector3D MajorAxis,
    Vector3D MinorAxis,
    double SemiMajor,
    double Eccentricity,
    double Anomaly,
    double Mu)
{
    /// <summary>
    /// Czy orbita się zamyka. Decyduje znak energii, a nie mimośród poniżej 1,
    /// bo przy locie w pionie mimośród zaokrągla się do 1.
    /// </summary>
    public bool Closed => SemiMajor > 0;

    /// <summary>Najmniejsza odległość od środka ciała, metry.</summary>
    public double Periapsis => SemiMajor * (1 - Eccentricity);

    /// <summary>Największa odległość od środka ciała, metry.</summary>
    public double Apoapsis => Closed
        ? SemiMajor * (1 + Eccentricity)
        : double.PositiveInfinity;

    /// <summary>Czas jednego obiegu, sekundy.</summary>
    public double Period =>
        Math.Tau * Math.Sqrt(SemiMajor * SemiMajor * SemiMajor / Mu);

    /// <summary>Sekundy do apocentrum. Tylko dla orbity zamkniętej.</summary>
    public double TimeToApoapsis
    {
        get
        {
            // Równanie Keplera: anomalia średnia rośnie równo z czasem.
            double mean = Anomaly - Eccentricity * Portable.Sin(Anomaly);
            double time = (Math.PI - mean) / Math.Tau * Period;
            return time < 0 ? time + Period : time;
        }
    }

    /// <summary>
    /// Punkt elipsy względem środka przyciągania dla podanej anomalii
    /// mimośrodowej w radianach.
    /// </summary>
    public Vector3D At(double anomaly) =>
        MajorAxis * (Portable.Cos(anomaly) - Eccentricity)
        + MinorAxis * Portable.Sin(anomaly);

    /// <summary>
    /// Wyznacza orbitę z położenia (m) i prędkości (m/s) względem środka.
    /// </summary>
    public static Orbit From(Vector3D position, Vector3D velocity, double mu)
    {
        double distance = position.Length;
        double semiMajor =
            1 / (2 / distance - Dot(velocity, velocity) / mu);

        Vector3D momentum = Cross(position, velocity);
        Vector3D eccentricityVector =
            Cross(velocity, momentum) / mu - position / distance;
        double eccentricity = eccentricityVector.Length;
        Vector3D toPeriapsis = eccentricity > 1e-9
            ? eccentricityVector / eccentricity
            : position / distance;

        // Wzory przez iloczyn r·v działają też dla lotu dokładnie w pionie,
        // gdzie półoś mała znika.
        double radial = Dot(position, velocity)
            / Math.Sqrt(mu * Math.Abs(semiMajor));
        double anomaly = semiMajor > 0
            ? Portable.Atan2(radial, 1 - distance / semiMajor)
            : Portable.Asinh(radial / eccentricity);
        double semiMinor = Math.Abs(semiMajor)
            * Math.Sqrt(Math.Abs(1 - eccentricity * eccentricity));

        return new(
            toPeriapsis * semiMajor,
            Cross(momentum.Unit, toPeriapsis) * semiMinor,
            semiMajor,
            eccentricity,
            anomaly,
            mu);
    }
}
