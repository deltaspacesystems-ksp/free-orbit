using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>
/// Przewidywany tor statku bez ciągu: pełne n-body w przód, zapisane
/// względem ciała odniesienia.
/// </summary>
public sealed class Trajectory(StarSystem system)
{
    const int MaxPoints = 2000;

    /// <summary>Najbliższe przejście obok innego ciała.</summary>
    /// <param name="Body">Numer ciała.</param>
    /// <param name="Altitude">Wysokość w metrach; 0 = uderzenie.</param>
    /// <param name="SecondsAhead">Za ile sekund.</param>
    /// <param name="Point">Numer punktu w <see cref="Points"/>.</param>
    public readonly record struct Approach(
        int Body, double Altitude, double SecondsAhead, int Point);

    /// <summary>Czy tor kończy się uderzeniem w ostatnim punkcie.</summary>
    public bool Hit { get; private set; }

    readonly NBody ahead = new(system.State.Mu, crafts: 1);

    /// <summary>Kolejne punkty toru względem ciała odniesienia, m.</summary>
    public List<Vector3D> Points { get; } = new(MaxPoints);

    /// <summary>Numer punktu pierwszego apocentrum, -1 = nie ma.</summary>
    public int Apoapsis { get; private set; }

    /// <summary>Numer punktu pierwszego perycentrum, -1 = nie ma.</summary>
    public int Periapsis { get; private set; }

    /// <summary>
    /// Najbliższe przejście obok innego ciała, jeśli tor wchodzi w jego
    /// okolicę.
    /// </summary>
    public Approach? Closest { get; private set; }

    /// <summary>
    /// Liczy jeden pełny obieg, a gdy go nie ma: do uderzenia albo do
    /// wyczerpania limitu punktów.
    /// </summary>
    public void Predict(Craft craft)
    {
        Start(craft);
        int slot = ahead.Mu.Length;
        double turned = 0;
        while (true)
        {
            Vector3D position = ahead.Positions[slot];
            Points.Add(position - ahead.Positions[craft.Reference]);
            MarkExtremes();
            turned += LastTurn();
            Hit = PassBodies(position, craft.Reference);
            if (Hit || turned >= Math.Tau || Points.Count == MaxPoints) return;
            ahead.Step(ahead.SafeStep());
        }
    }

    void Start(Craft craft)
    {
        int slot = ahead.Mu.Length;
        ahead.CopyFrom(system.State);
        ahead.Positions[slot]  = system.State.Positions[craft.Slot];
        ahead.Velocities[slot] = system.State.Velocities[craft.Slot];
        Points.Clear();
        (Apoapsis, Periapsis, Closest) = (-1, -1, null);
    }

    // Kąt w radianach między dwoma ostatnimi punktami.
    double LastTurn()
    {
        if (Points.Count < 2) return 0;
        Vector3D from = Points[^2], to = Points[^1];
        return Math.Atan2(Cross(from, to).Length, Dot(from, to));
    }

    void MarkExtremes()
    {
        if (Points.Count < 3) return;
        int middle = Points.Count - 2;
        double before = Points[^3].Length;
        double here   = Points[^2].Length;
        double after  = Points[^1].Length;
        if (Apoapsis < 0 && here > before && here >= after) Apoapsis = middle;
        if (Periapsis < 0 && here < before && here <= after) Periapsis = middle;
    }

    // Zwraca true, gdy tor uderza w którekolwiek ciało.
    bool PassBodies(Vector3D position, int reference)
    {
        bool hit = false;
        for (int i = 0; i < system.Bodies.Length; i++)
        {
            double altitude = (position - ahead.Positions[i]).Length
                - system.Bodies[i].Radius;
            hit |= altitude < 0;

            bool background = i == reference
                || system.Parent[i] < 0
                || i == system.Parent[reference];
            double closest = Closest?.Altitude ?? double.MaxValue;
            if (background || altitude >= closest) continue;
            if (altitude >= system.Influence(ahead, i)) continue;
            double seconds = ahead.Time - system.State.Time;
            Closest = new(i, Math.Max(altitude, 0), seconds, Points.Count - 1);
        }
        return hit;
    }
}
