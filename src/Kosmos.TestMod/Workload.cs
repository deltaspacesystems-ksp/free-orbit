namespace Kosmos.Checks;

/// <summary>
/// Rachunki, jakie robi zwykły mod: pętle, tablice, ułamki, struktury
/// i krótkie metody. Mierzą szybkość interpretera i, jak
/// <see cref="Language"/>, muszą dać ten sam wynik co .NET.
/// </summary>
public static class Workload
{
    readonly struct Arrow(double x, double y)
    {
        public readonly double X = x, Y = y;
        public double Length => Math.Sqrt(X * X + Y * Y);

        public static Arrow operator +(Arrow a, Arrow b) =>
            new(a.X + b.X, a.Y + b.Y);

        public static Arrow operator *(Arrow a, double by) =>
            new(a.X * by, a.Y * by);
    }

    sealed class Probe
    {
        public Arrow Place = new(1, 0), Speed = new(0, 1);
        public int Ticks;

        public void Step(double seconds)
        {
            double distance = Place.Length;
            double pull = -1 / (distance * distance * distance);
            Speed += Place * (pull * seconds);
            Place += Speed * seconds;
            Ticks++;
        }
    }

    /// <summary>Wyniki wszystkich rachunków naraz.</summary>
    public static string Results() =>
        $"{Primes(1500)} {Orbit(400)} {Series(3000)} {Climb(13)}";

    static int Primes(int limit)
    {
        var crossed = new bool[limit];
        int found = 0;
        for (int i = 2; i < limit; i++)
        {
            if (crossed[i]) continue;
            found++;
            for (int j = i * 2; j < limit; j += i) crossed[j] = true;
        }
        return found;
    }

    static double Orbit(int steps)
    {
        var probe = new Probe();
        for (int i = 0; i < steps; i++) probe.Step(0.01);
        return probe.Place.X + probe.Ticks;
    }

    static double Series(int count)
    {
        double sum = 0;
        for (int i = 0; i < count; i++)
        {
            double part = 1.0 / (2 * i + 1);
            sum += (i & 1) == 0 ? part : -part;
        }
        return sum * 4;
    }

    static int Climb(int stairs) =>
        stairs < 2 ? 1 : Climb(stairs - 1) + Climb(stairs - 2);
}
