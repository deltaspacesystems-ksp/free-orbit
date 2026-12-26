namespace Kosmos;

/// <summary>
/// Miejsce kamery wśród skał pierścienia. Skały leżą w kratkach, a kratki
/// w rzędach wzdłuż orbity. Każdy rząd krąży z prędkością swojej orbity,
/// więc statek na kołowej orbicie w pierścieniu widzi skały prawie
/// nieruchome. Kratki rysuje <c>rings.glsl</c>.
/// </summary>
/// <param name="Across">Od początku rzędu, na zewnątrz, 0..Row, m.</param>
/// <param name="Along">
/// Wzdłuż orbity w układzie rzędu, 0..Period, m.
/// </param>
/// <param name="Above">Nad płaszczyzną pierścieni, na północ, m.</param>
/// <param name="Drift">
/// O tyle metrów następny rząd na zewnątrz wyprzedza ten, modulo Period.
/// </param>
/// <param name="RowNumber">Numer rzędu, licząc od środka ciała.</param>
/// <param name="Reach">Odległość od osi ciała, m.</param>
public readonly record struct RingSpot(
    double Across, double Along, double Above,
    double Drift, int RowNumber, double Reach)
{
    /// <summary>Szerokość rzędu, m; jak ROW w rings.glsl.</summary>
    public const double Row = 240;

    /// <summary>Po tylu metrach skały w rzędzie się powtarzają.</summary>
    public const double Period = 64 * Row;

    // shortcut: w pasie prędkość rzędów rośnie liniowo, a wzór skał zmienia
    // się na jego granicy co 983 km. Gdy to będzie widać: przerwa na granicy.
    const int Belt = 4096;

    /// <summary>Miejsce punktu względem środka ciała.</summary>
    /// <param name="camera">Punkt względem środka ciała, m.</param>
    /// <param name="pole">Kierunek bieguna północnego.</param>
    /// <param name="mu">Stała grawitacyjna razy masa ciała, m³/s².</param>
    /// <param name="time">Czas świata, s.</param>
    public static RingSpot At(
        Vector3D camera, Vector3D pole, double mu, double time)
    {
        double above = Vector3D.Dot(camera, pole);
        Vector3D outward = camera - pole * above;
        double reach = outward.Length;
        int row = (int)(reach / Row);
        int middle = row / Belt * Belt + Belt / 2;

        // Obwód to całkowita liczba powtórzeń, więc wzór nie ma szwu.
        double radius = Math.Round(middle * Row * Math.Tau / Period)
            * Period / Math.Tau;
        double speed = Math.Sqrt(mu / radius);
        double slower = -1.5 * speed / radius * Row;
        double drift = Math.IEEERemainder(slower * time, Period);

        Vector3D start = Vector3D.Cross(
            pole, Math.Abs(pole.X) < 0.7 ? new(1, 0, 0) : new(0, 1, 0)).Unit;
        double angle = Portable.Atan2(
            Vector3D.Dot(outward, Vector3D.Cross(pole, start)),
            Vector3D.Dot(outward, start));
        double along = radius * angle
            - Math.IEEERemainder(speed * time, Period)
            - (row - middle) * drift;
        return new(
            reach - row * Row, along - Math.Floor(along / Period) * Period,
            above, drift, row, reach);
    }
}
