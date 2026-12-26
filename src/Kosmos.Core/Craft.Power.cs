using static Kosmos.Vector3D;

namespace Kosmos;

// Prąd: panele, akumulatory i wszystko, co go zużywa.
public sealed partial class Craft
{
    // Tyle czasu mija, zanim rozpadnie się połowa plutonu, s.
    const double Year = 365.25 * 86_400;

    // Odcięte urządzenia wracają przy takim naładowaniu.
    const double BackAt = 0.02;

    // Ogniwa paliwowe oszczędzają paliwo: ruszają przy takim naładowaniu,
    // a przy takim pracują pełną mocą.
    const double CellsStart = 0.6, CellsFull = 0.3;

    // Silniczki i koła reakcyjne bez ruchu steru biorą tyle swojej mocy.
    const double IdleShare = 0.1;

    /// <summary>Energia w akumulatorach, J.</summary>
    public double Charge { get; internal set; }

    /// <summary>Czy urządzenia mają prąd. Bez niego statek nie reaguje.
    /// </summary>
    public bool Powered { get; internal set; } = true;

    /// <summary>Naładowanie akumulatorów, 0 do 1.</summary>
    public double ChargeShare =>
        Rocket.Battery.Capacity > 0 ? Charge / Rocket.Battery.Capacity : 0;

    /// <summary>Napięcie, prąd i moc w tej chwili.</summary>
    public Grid Grid => Measure(out _);

    /// <summary>
    /// Moc części w tej chwili, W: dodatnia, gdy daje, ujemna, gdy bierze.
    /// </summary>
    public double PowerOf(PlacedPart part) =>
        PowerOf(part, Rocket.HasPanels ? SunHere : default);

    // Światło na statku, w jego własnym układzie.
    Vector3D SunHere => Turning.RotateBack(
        Rotation, Sunlight.At(world.System, State.Positions[Slot]));

    double PowerOf(PlacedPart part, Vector3D sun)
    {
        PartType type = part.Type;
        bool folded = type.OpenModel != null && !IsOn(part);
        if (type.Power == 0 || folded || Crashed) return 0;
        if (type.Kind == PartKind.Solar)
            return type.Power * Sunward(part, sun);
        if (type.Power > 0)
            return type.FuelRate > 0 && Fuel <= Solid ? 0
                : type.HalfLife == 0 ? type.Power
                : type.Power * Portable.Pow(
                    0.5, State.Time / (type.HalfLife * Year));
        return !Powered ? 0 : type.Kind switch
        {
            PartKind.Engine => Rocket.Engines.Contains(part) && Throttled
                ? type.Power * Input.Throttle : 0,
            PartKind.Thruster => type.Power
                * (IdleShare + (1 - IdleShare) * steering),
            _ => type.Power,
        };
    }

    // Część światła, którą łapie panel. Rozkładany obraca się wokół
    // swojego masztu za słońcem, a przyklejony do kadłuba patrzy w bok.
    static double Sunward(PlacedPart part, Vector3D sun)
    {
        Vector3D outward = Turning.Rotate(part.Rotation, new(0, 0, 1));
        return part.Type.OpenModel != null
            ? Cross(sun, outward).Length
            : Math.Max(Dot(sun, outward), 0);
    }

    // Bilans mocy. Burnt to paliwo dla ogniw paliwowych, kg/s.
    Grid Measure(out double burnt)
    {
        burnt = 0;
        if (Rocket.PoweredParts.Length == 0) return default;
        Vector3D sun = Rocket.HasPanels ? SunHere : default;
        double made = 0, used = 0, cells = 0, burning = 0;
        foreach (PlacedPart part in Rocket.PoweredParts)
        {
            double power = PowerOf(part, sun);
            if (power < 0) used -= power;
            else if (part.Type.FuelRate > 0)
            {
                cells += power;
                burning += power * part.Type.FuelRate;
            }
            else made += power;
        }
        Battery battery = Rocket.Battery;
        double share = ChargeShare;
        if (cells > 0)
        {
            double working = Math.Clamp(
                battery.Capacity > 0
                    ? (CellsStart - share) / (CellsStart - CellsFull)
                    : (used - made) / cells,
                0, 1);
            made += cells * working;
            const double joulesPerKilowattHour = 3.6e6;
            burnt = burning * working / joulesPerKilowattHour;
        }
        if (battery.Capacity == 0)
            return new(battery.Nominal, 0, made, used);

        // Pełny akumulator nie przyjmuje nic, a pusty nic nie oddaje.
        double lacking = Math.Clamp(
            used - made, share >= 1 ? 0 : -battery.FastestCharge,
            share <= 0 ? 0 : double.MaxValue);
        double amps = battery.Current(share, lacking);
        return new(
            battery.OpenVolts(share) - amps * battery.Ohms, amps, made, used);
    }

    void UsePower(double seconds)
    {
        if (Rocket.PoweredParts.Length == 0) return;
        Grid grid = Measure(out double burnt);
        Fuel = Math.Max(Fuel - burnt * seconds, Solid);
        Battery battery = Rocket.Battery;
        Charge = Math.Clamp(
            Charge - grid.Amps * battery.OpenVolts(ChargeShare) * seconds,
            0, battery.Capacity);
        if (Powered) Powered = Charge > 0 || grid.Made >= grid.Used;
        // Bez akumulatora włącza się próbnie i zaraz wie, czy starcza.
        else Powered = battery.Capacity > 0
            ? ChargeShare > BackAt : grid.Made > 0;
    }
}
