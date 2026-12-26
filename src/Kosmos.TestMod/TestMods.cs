using FreeOrbit;

namespace Kosmos.TestMod;

/// <summary>
/// Pamięta różne rzeczy i pcha pierwszy statek w górę; testy sprawdzają, czy
/// zapis gry i gracze w sieci widzą to samo.
/// </summary>
public sealed class Remembering : Mod
{
    sealed class Visit(Ship ship, double time)
    {
        public readonly Ship Ship = ship;
        public double Time = time;
        public Visit? Before;
    }

    static int started;

    readonly Dictionary<Ship, List<Vector>> places = [];
    readonly Random random = new(7);
    readonly object[] mixed = [1, "tekst", 2.5, new Vector(1, 2, 3)];
    Func<double, double>? change;
    Visit? last;
    IEnumerator<int>? counting;
    double sum;

    public override void Start()
    {
        started++;
        double factor = random.Next(2, 5);
        change = value => value * factor + started;
        counting = Count().GetEnumerator();
    }

    static IEnumerable<int> Count()
    {
        for (int i = 0; ; i = (i + 1) % 1000) yield return i;
    }

    public override void Tick()
    {
        foreach (Ship ship in Game.Ships)
        {
            if (!places.TryGetValue(ship, out List<Vector>? list))
                places[ship] = list = [];
            if (Game.Ticks % 10 == 0) list.Add(ship.SurfaceVelocity);
            if (list.Count > 5) list.RemoveAt(0);
            ship.Show("Suma", $"{sum:F1}");
        }
        counting!.MoveNext();
        sum += change!(random.NextDouble()) + counting.Current;
        if (Game.Ticks % 25 == 0 && Game.Ships.Length > 0)
            last = new(Game.Ships[0], Game.Time) { Before = Recent(last) };
        if (last != null) mixed[0] = last.Time;
        foreach (Ship ship in Game.Ships.Take(1))
            ship.Push(ship.Up * (ship.Mass * 12));
    }

    // Tylko dwa ostatnie wpisy, żeby stan nie rósł.
    static Visit? Recent(Visit? visit)
    {
        if (visit?.Before != null) visit.Before.Before = null;
        return visit;
    }
}

/// <summary>Psuje się, gdy test ustawi umówiony ciąg.</summary>
public sealed class Breaking : Mod
{
    readonly List<int[]> hoard = [];

    public override void Tick()
    {
        foreach (Ship ship in Game.Ships)
        {
            if (ship.Throttle == 0.125) while (true) { }
            if (ship.Throttle == 0.25) hoard.Add(new int[90_000]);
            if (ship.Throttle == 0.375) Deeper(1);
            if (ship.Throttle == 0.5) throw new FormatException("umyślnie");
        }
    }

    static int Deeper(int level) => Deeper(level + 1) + 1;
}
