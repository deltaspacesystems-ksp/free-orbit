using System.Numerics;

namespace Kosmos.Interface;

/// <summary>
/// Wydłuża na ekranie czarną wyspę z kamerą iPhone'a i pokazuje w niej
/// paliwo i prąd. Prawdziwej system nie oddaje programowi, który jest na
/// ekranie, więc gra rysuje swoją dookoła.
/// </summary>
static class Island
{
    // Wymiary w punktach iOS-a; wyspa stoi pośrodku pasa przy krawędzi.
    const float Strip = 59;
    const float HoleHalf = 63;          // pół długości prawdziwej wyspy
    const float HalfWidth = 24;
    const float Room = 46;              // na jedną liczbę, nad i pod
    const float BarWidth = 26;

    /// <summary>Rysuje wyspę.</summary>
    /// <param name="ui">Interfejs z ustawionym <see cref="Ui.Inset"/>.
    /// </param>
    /// <param name="side">-1 po lewej, 1 po prawej, 0 = nie ma.</param>
    /// <param name="craft">Statek gracza.</param>
    public static void Draw(Ui ui, int side, Craft craft)
    {
        if (side == 0 || ui.Inset <= 0) return;
        float strip = ui.Inset / ui.Scale;
        float point = strip / Strip;
        var center = new Vector2(
            side < 0 ? -strip / 2 : ui.Width + strip / 2, ui.Height / 2);
        bool electric = craft.Rocket.Battery.Capacity > 0;
        // Bez akumulatora dół kończy się tuż za prawdziwą wyspą.
        float above = HoleHalf + Room, below = HoleHalf + (electric ? Room : 6);
        ui.Box(
            new(
                center.X - HalfWidth * point, center.Y - above * point,
                2 * HalfWidth * point, (above + below) * point),
            new(0, 0, 0, 1), HalfWidth * point);

        float fuel = (float)FlightScreen.FuelLeft(craft);
        Show(ui, center, -1, point, "Paliwo", fuel, fuel < 0.1f);
        if (electric)
            Show(
                ui, center, 1, point, "Prąd", (float)craft.ChargeShare,
                !craft.Powered || FlightScreen.LowCharge(craft));
    }

    // Liczba nad wyspą (end = -1) albo pod nią (1).
    static void Show(
        Ui ui, Vector2 center, int end, float point, string name,
        float share, bool alarm)
    {
        // Zaokrąglony koniec jest wąski, więc napisy trzymają się wyspy.
        float middle = center.Y + end * (HoleHalf + 0.42f * Room) * point;
        Vector4 color = alarm ? Palette.Signal : Palette.Light;
        ui.Text(
            name, center.X, middle - 14 * point, 5 * point, Palette.Muted,
            Align.Center);
        ui.Text(
            $"{share * 100:F0}%", center.X, middle - 5 * point, 8 * point,
            color, Align.Center);
        var bar = new Area(
            center.X - BarWidth / 2 * point, middle + 7 * point,
            BarWidth * point, 2.5f * point);
        ui.Box(bar, Palette.Muted with { W = 0.35f }, bar.Height / 2);
        ui.Box(
            bar with { Width = bar.Width * Math.Clamp(share, 0, 1) }, color,
            bar.Height / 2);
    }
}
