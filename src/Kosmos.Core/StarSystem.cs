namespace Kosmos;

/// <summary>
/// Ciała z plików, ustawione na orbitach startowych. Ciało nadrzędne ma
/// zawsze mniejszy numer niż to, co wokół niego krąży.
/// </summary>
public sealed class StarSystem
{
    /// <summary>Wszystkie ciała; numer w tablicy to numer ciała.</summary>
    public readonly Body[] Bodies;

    /// <summary>Wokół czego krąży ciało; -1 = środek układu.</summary>
    public readonly int[] Parent;

    /// <summary>Położenia i prędkości ciał oraz statków.</summary>
    public NBody State { get; private set; }

    /// <summary>
    /// Numer ciała, od którego zaczyna się grę: z platformą i z roślinami,
    /// a gdy takiego nie ma, pierwsze z platformą.
    /// </summary>
    public int Home => Array.FindIndex(
        Bodies,
        body => body.LaunchSites.Length > 0
            && (body.Ground == GroundKind.Living || !HasLivingHome));

    bool HasLivingHome => Array.Exists(
        Bodies,
        body => body.LaunchSites.Length > 0
            && body.Ground == GroundKind.Living);

    /// <summary>Ustawia ciała zgodnie z plikami.</summary>
    /// <exception cref="InvalidDataException">
    /// Orbity są sprzeczne albo nie ma jednego środka układu.
    /// </exception>
    public StarSystem(IReadOnlyDictionary<string, Body> content)
    {
        string[] order = ParentsFirst(content);
        Bodies = [.. order.Select(id => content[id])];
        Parent = [.. Bodies.Select(b => Array.IndexOf(order, b.Orbit?.Around))];
        if (Parent.Count(parent => parent < 0) != 1)
            throw new InvalidDataException(
                "exactly one body must have no \"orbit\" "
                + "(the centre of the system)");

        State = new NBody(
            [.. Bodies.Select(b => b.Mu)], crafts: 0,
            [
                .. Bodies.Index()
                    .Where(entry => entry.Item.Oblateness > 0)
                    .Select(entry => new NBody.Oblate(
                        entry.Index,
                        entry.Item.Oblateness
                            * entry.Item.Radius * entry.Item.Radius,
                        entry.Item.NorthPole)),
            ]);
        PlaceOnOrbits();
        StopDrifting();
    }

    /// <summary>Kolejność ciał: nadrzędne przed swoimi księżycami.
    /// </summary>
    internal static string[] ParentsFirst(
        IReadOnlyDictionary<string, Body> content)
    {
        var order = new List<string>();
        while (order.Count < content.Count)
        {
            int before = order.Count;
            foreach (var (id, body) in content)
            {
                bool ready = body.Orbit is not { } orbit
                    || order.Contains(orbit.Around);
                if (ready && !order.Contains(id)) order.Add(id);
            }
            if (order.Count == before)
                throw new InvalidDataException(
                    "the orbits make no sense: "
                    + string.Join(", ", content.Keys.Except(order))
                    + " circles a missing body or itself");
        }
        return [.. order];
    }

    void PlaceOnOrbits()
    {
        for (int i = 1; i < Bodies.Length; i++)
        {
            int parent = Parent[i];
            var (position, velocity) =
                Bodies[i].Orbit!.Start(
                    State.Mu[parent] + State.Mu[i], Bodies[parent]);
            State.Positions[i]  = State.Positions[parent] + position;
            State.Velocities[i] = State.Velocities[parent] + velocity;
        }
    }

    // Całość ma stać w miejscu, a nie powoli odpływać, więc zero układu
    // przenosimy do środka masy.
    void StopDrifting()
    {
        double total = State.Mu.Sum();
        Vector3D center = default, drift = default;
        for (int i = 0; i < Bodies.Length; i++)
        {
            center += State.Positions[i] * (State.Mu[i] / total);
            drift  += State.Velocities[i] * (State.Mu[i] / total);
        }
        for (int i = 0; i < Bodies.Length; i++)
        {
            State.Positions[i]  -= center;
            State.Velocities[i] -= drift;
        }
    }

    internal void AddCraft()
    {
        int crafts = State.Positions.Length - State.Mu.Length;
        var bigger = new NBody(State.Mu, crafts + 1, State.Flattened);
        bigger.CopyFrom(State);
        State = bigger;
    }

    /// <param name="removed">Który z kolei statek, od zera.</param>
    internal void RemoveCraft(int removed)
    {
        int slot = State.Mu.Length + removed;
        int after = State.Positions.Length - slot - 1;
        var smaller = new NBody(
            State.Mu, State.Positions.Length - State.Mu.Length - 1,
            State.Flattened);
        smaller.CopyFrom(State);
        Array.Copy(
            State.Positions, slot + 1, smaller.Positions, slot, after);
        Array.Copy(
            State.Velocities, slot + 1, smaller.Velocities, slot, after);
        State = smaller;
    }

    /// <summary>
    /// Promień w metrach, w którym ciało jest sensownym punktem odniesienia.
    /// Nie wpływa na fizykę, tylko na ekran, kamerę i autopilota.
    /// </summary>
    public double Influence(NBody state, int body)
    {
        int parent = Parent[body];
        if (parent < 0) return double.PositiveInfinity;
        double distance =
            (state.Positions[body] - state.Positions[parent]).Length;
        return distance * Portable.Pow(state.Mu[body] / state.Mu[parent], 0.4);
    }

    /// <summary>
    /// Numer ciała, względem którego najlepiej opisywać ruch w tym punkcie.
    /// </summary>
    public int ReferenceFor(Vector3D position)
    {
        int best = 0;
        for (int i = 1; i < Bodies.Length; i++)
        {
            double distance = (position - State.Positions[i]).Length;
            if (Parent[i] == best && distance < Influence(State, i)) best = i;
        }
        return best;
    }
}
