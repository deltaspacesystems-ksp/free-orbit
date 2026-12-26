namespace Kosmos;

/// <summary>
/// Drgania kamery: rosną z przeciążeniem, a nagła zmiana, na przykład
/// odpalenie silnika albo odrzucenie członu, szarpie obrazem.
/// </summary>
sealed class CameraShake
{
    const double Calm = 1.15;           // g, do tylu obraz stoi
    const double PerLoad = 0.0011;      // rad na każde g więcej
    const double PerJolt = 0.0045;      // rad na każde g nagłej zmiany
    const double Most = 0.012;          // rad
    const double Fading = 0.35;         // s, tyle trwa szarpnięcie
    const double Following = 0.12;      // s

    double usual = 1, jolt, clock;

    /// <summary>Największe wychylenie w tej chwili, rad.</summary>
    public double Size { get; private set; }

    /// <summary>Uwzględnia przeciążenie w następnej klatce.</summary>
    /// <param name="load">Przeciążenie, g.</param>
    /// <param name="seconds">Czas od poprzedniej klatki.</param>
    public void Feel(double load, double seconds)
    {
        clock += seconds;
        double change = Math.Abs(load - usual);
        usual += (load - usual) * (1 - Math.Exp(-seconds / Following));
        jolt = Math.Max(
            jolt * Math.Exp(-seconds / Fading), PerJolt * change);
        Size = Math.Min(PerLoad * Math.Max(load - Calm, 0) + jolt, Most);
    }

    /// <summary>Zapomina wszystko, na przykład przy nowej rakiecie.
    /// </summary>
    public void Rest(double load) => (usual, jolt, Size) = (load, 0, 0);

    /// <summary>Widok po wychyleniu kamery.</summary>
    /// <param name="view">Widok spokojnej kamery.</param>
    /// <param name="strength">Mnożnik z ustawień.</param>
    public View Shaken(in View view, double strength)
    {
        double size = Size * strength;
        if (size < 1e-6) return view;
        double aside = size * Wave(5.3, 8.9, 0), up = size * Wave(6.1, 9.7, 2);
        double roll = 0.7 * size * Wave(3.7, 7.3, 4);
        Vector3D right = (view.Right + view.Forward * aside + view.Up * roll)
            .Unit;
        Vector3D over = view.Up + view.Forward * up;
        return view with
        {
            Right = right,
            Up    = (over - right * Vector3D.Dot(over, right)).Unit,
        };
    }

    // Dwa niewspółmierne drgania (Hz) wyglądają jak przypadkowe.
    double Wave(double slow, double fast, double phase) =>
        0.6 * Math.Sin(Math.Tau * slow * clock + phase)
        + 0.4 * Math.Sin(Math.Tau * fast * clock + 2 * phase);
}
