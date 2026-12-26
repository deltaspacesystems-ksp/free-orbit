using FreeOrbit;

namespace MiekkieLadowanie;

/// <summary>
/// Silniczki do lądowania: hamują spadający statek tak późno, jak się da,
/// i mówią, z jaką prędkością usiadł.
/// </summary>
public sealed class SoftLanding : Mod
{
    const double Highest = 3000;        // m, wyżej nic nie robią
    const double TouchdownSpeed = 2;    // m/s
    const double Strongest = 40;        // m/s², największe hamowanie
    const double Planned = 15;          // m/s², reszta to zapas

    // Pola moda same trafiają do zapisu gry i do graczy w sieci.
    readonly Dictionary<Ship, double> falling = [];

    public override void Tick()
    {
        foreach (Ship ship in Game.Ships) Watch(ship);
    }

    void Watch(Ship ship)
    {
        double speed = -Vector.Dot(ship.SurfaceVelocity, ship.Up);
        if (ship.Landed || ship.Crashed)
        {
            if (falling.Remove(ship, out double last) && !ship.Crashed)
                Game.Notify($"Lądowanie z prędkością {last:F1} m/s");
            return;
        }
        if (speed <= 0 || ship.Height > Highest) return;

        falling[ship] = speed;
        // Najszybciej, jak wolno, żeby wyhamować przed gruntem.
        double allowed =
            Math.Sqrt(2 * Planned * ship.Height) + TouchdownSpeed;
        double wanted = Planned + ship.Body.SurfaceGravity
            + (speed - allowed) * 5;
        bool brakes = speed > allowed;
        if (brakes)
            ship.Push(ship.Up * (ship.Mass * Math.Min(wanted, Strongest)));
        ship.Show(
            "Lądowanie", brakes ? $"hamuje, {speed:F0} m/s" : "czeka");
    }
}
