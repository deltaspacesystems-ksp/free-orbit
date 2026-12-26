using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Co dzieje się w wybranym punkcie toru.</summary>
public enum MarkKind
{
    /// <summary>Najdalej od środka ciała.</summary>
    Apoapsis,
    /// <summary>Najbliżej środka ciała.</summary>
    Periapsis,
    /// <summary>Wejście w okolicę innego ciała.</summary>
    Encounter,
    /// <summary>Uderzenie w powierzchnię.</summary>
    Impact,
}

/// <summary>
/// Przewidywany tor statku bez ciągu: n-body w przód z ciałami, które się
/// liczą, dzielone na odcinki wokół kolejnych ciał.
/// </summary>
/// <remarks>
/// Odcinek wokół ciała, które statek dopiero spotka, jest narysowany tam,
/// gdzie to ciało będzie w chwili spotkania. Pomijane są księżyce lżejsze
/// niż <see cref="Weightless"/> planety: prawie nie ciągną, a okrążają ją
/// tak szybko, że wymuszałyby krok kilkudziesięciu sekund.
/// </remarks>
public sealed class Trajectory(StarSystem system)
{
    const int MaxPoints = 3000, MaxLegs = 6;

    // Masa w stosunku do ciała nadrzędnego, od której ciało się liczy.
    const double Weightless = 1e-7;

    // Dla planet wokół gwiazdy: łapie Plutona, pomija planetoidy.
    const double WeightlessPlanet = 1e-9;

    /// <summary>Najbliższe przejście obok innego ciała.</summary>
    /// <param name="Body">Numer ciała.</param>
    /// <param name="Altitude">Wysokość w metrach; 0 = uderzenie.</param>
    /// <param name="SecondsAhead">Za ile sekund.</param>
    /// <param name="Point">Numer punktu w <see cref="Points"/>.</param>
    public readonly record struct Approach(
        int Body, double Altitude, double SecondsAhead, int Point);

    /// <summary>Odcinek toru wokół jednego ciała.</summary>
    /// <param name="Body">Numer ciała.</param>
    /// <param name="First">Numer pierwszego punktu.</param>
    /// <param name="Center">
    /// Gdzie rysować środek ciała, m względem ciała odniesienia statku.
    /// </param>
    public readonly record struct Leg(int Body, int First, Vector3D Center);

    /// <summary>Punkt toru wart podpisu.</summary>
    /// <param name="Kind">Co się w nim dzieje.</param>
    /// <param name="Body">Numer ciała, którego dotyczy.</param>
    /// <param name="Point">Numer punktu w <see cref="Points"/>.</param>
    /// <param name="Altitude">Wysokość nad ciałem, m.</param>
    /// <param name="SecondsAhead">Za ile sekund.</param>
    public readonly record struct Mark(
        MarkKind Kind, int Body, int Point, double Altitude,
        double SecondsAhead);

    /// <summary>Najmniejsza odległość od wybranego celu.</summary>
    /// <param name="Ship">Gdzie będzie wtedy statek, jak punkty.</param>
    /// <param name="Target">Gdzie będzie wtedy cel, jak punkty.</param>
    /// <param name="Distance">Odległość od jego środka, m.</param>
    /// <param name="SecondsAhead">Za ile sekund.</param>
    public readonly record struct Meeting(
        Vector3D Ship, Vector3D Target, double Distance, double SecondsAhead);

    NBody ahead = new([], crafts: 1);
    int[] members = [];         // numery ciał, które liczy ahead
    double[] influence = [];    // promień okolicy, dla members

    /// <summary>Numer ciała, do którego leci gracz; brak = null.</summary>
    public int? Target { get; set; }

    /// <summary>Czy tor kończy się uderzeniem w ostatnim punkcie.</summary>
    public bool Hit { get; private set; }

    /// <summary>Kolejne punkty toru względem ciała odniesienia, m.</summary>
    public List<Vector3D> Points { get; } = new(MaxPoints);

    /// <summary>Odcinki wokół kolejnych ciał.</summary>
    public List<Leg> Legs { get; } = new(MaxLegs);

    /// <summary>Punkty do podpisania.</summary>
    public List<Mark> Marks { get; } = [];

    /// <summary>
    /// Najbliższe przejście obok innego ciała, jeśli tor wchodzi w jego
    /// okolicę.
    /// </summary>
    public Approach? Closest { get; private set; }

    /// <summary>Najbliższe spotkanie z celem.</summary>
    public Meeting? Nearest { get; private set; }

    /// <summary>
    /// Liczy tor do pełnego okrążenia ciała, przy którym statek zostaje, do
    /// uderzenia albo do wyczerpania limitu punktów.
    /// </summary>
    public void Predict(Craft craft)
    {
        Start(craft);
        int slot = members.Length;
        int home = Array.IndexOf(members, craft.Reference);
        int frame = home;
        double turned = 0;
        Vector3D last = default, beforeLast = default;
        while (true)
        {
            Vector3D position = ahead.Positions[slot];
            int around = FrameAt(position);
            if (around != frame && Legs.Count < MaxLegs)
            {
                Enter(around, frame, home);
                frame = around;
                (turned, last, beforeLast) = (0, default, default);
            }
            Vector3D relative = position - ahead.Positions[frame];
            Points.Add(relative + Legs[^1].Center);
            MarkExtreme(beforeLast, last, relative, frame);
            if (last != default)
                turned += Portable.Atan2(
                    Cross(last, relative).Length, Dot(last, relative));
            (beforeLast, last) = (last, relative);
            MeetTarget(position, frame);
            Hit = PassBodies(position, craft.Reference);
            if (Hit || turned >= Math.Tau || Points.Count == MaxPoints) return;
            ahead.Step(ahead.SafeStep());
        }
    }

    double SecondsAhead => ahead.Time - system.State.Time;

    void Start(Craft craft)
    {
        int[] wanted =
        [
            .. Enumerable.Range(0, system.Bodies.Length)
                .Where(body => Counts(body, craft.Reference)),
        ];
        if (!wanted.SequenceEqual(members))
        {
            members = wanted;
            ahead = new(
                [.. members.Select(body => system.State.Mu[body])],
                crafts: 1,
                [
                    .. system.State.Flattened
                        .Where(planet => members.Contains(planet.Body))
                        .Select(planet => planet with
                        {
                            Body = Array.IndexOf(members, planet.Body),
                        }),
                ]);
            influence = new double[members.Length];
        }
        NBody now = system.State;
        for (int i = 0; i < members.Length; i++)
        {
            ahead.Positions[i]  = now.Positions[members[i]];
            ahead.Velocities[i] = now.Velocities[members[i]];
            influence[i] = system.Influence(now, members[i]);
        }
        ahead.Positions[^1]  = now.Positions[craft.Slot];
        ahead.Velocities[^1] = now.Velocities[craft.Slot];
        ahead.Time = now.Time;
        Points.Clear();
        Marks.Clear();
        Legs.Clear();
        Legs.Add(new(craft.Reference, 0, default));
        (Closest, Nearest) = (null, null);
    }

    // Czy ciało trzeba liczyć: gwiazda, planety, cel i duże księżyce tej
    // planety, przy której jest statek albo cel.
    bool Counts(int body, int reference)
    {
        int parent = system.Parent[body];
        if (parent < 0 || body == Target || IsAbove(body, reference))
            return true;
        double share = system.State.Mu[body] / system.State.Mu[parent];
        if (system.Parent[parent] < 0) return share > WeightlessPlanet;
        return share > Weightless && (IsAbove(parent, reference)
            || Target is { } target && IsAbove(parent, target));
    }

    // Czy body to other albo coś, wokół czego other krąży.
    bool IsAbove(int body, int other)
    {
        while (other >= 0 && other != body) other = system.Parent[other];
        return other >= 0;
    }

    // Najmniejsze ciało, w którego okolicy leży punkt; numer w members.
    int FrameAt(Vector3D position)
    {
        int best = 0;
        for (int i = 1; i < members.Length; i++)
            if (system.Parent[members[i]] == members[best]
                && (position - ahead.Positions[i]).Length < influence[i])
                best = i;
        return best;
    }

    void Enter(int around, int frame, int home)
    {
        bool outward = IsAbove(members[around], members[frame]);
        // Do ciała nadrzędnego wraca się tam, gdzie widać je teraz.
        Vector3D center = outward
            ? system.State.Positions[members[around]]
                - system.State.Positions[members[home]]
            : Legs[^1].Center + ahead.Positions[around]
                - ahead.Positions[frame];
        Legs.Add(new(members[around], Points.Count, center));
        if (!outward)
            Add(MarkKind.Encounter, around, Points.Count, influence[around]);
    }

    void Add(MarkKind kind, int member, int point, double distance) =>
        Marks.Add(new(
            kind, members[member], point,
            distance - system.Bodies[members[member]].Radius,
            SecondsAhead));

    // Pierwsze apocentrum i perycentrum na każdym odcinku.
    void MarkExtreme(
        Vector3D before, Vector3D middle, Vector3D after, int frame)
    {
        if (before == default) return;
        double here = middle.Length;
        bool high = here > before.Length && here >= after.Length;
        bool low = here < before.Length && here <= after.Length;
        if (!high && !low) return;
        MarkKind kind = high ? MarkKind.Apoapsis : MarkKind.Periapsis;
        int first = Legs[^1].First;
        if (!Marks.Exists(mark => mark.Kind == kind && mark.Point >= first))
            Add(kind, frame, Points.Count - 2, here);
    }

    void MeetTarget(Vector3D position, int frame)
    {
        if (Target is not { } target || target == members[frame]) return;
        Vector3D place = ahead.Positions[Array.IndexOf(members, target)];
        double distance = (position - place).Length;
        if (distance < (Nearest?.Distance ?? double.MaxValue))
            Nearest = new(
                Points[^1],
                place - ahead.Positions[frame] + Legs[^1].Center,
                distance, SecondsAhead);
    }

    // Zwraca true, gdy tor uderza w którekolwiek ciało.
    bool PassBodies(Vector3D position, int reference)
    {
        for (int i = 0; i < members.Length; i++)
        {
            int body = members[i];
            double altitude = (position - ahead.Positions[i]).Length
                - system.Bodies[body].Radius;
            if (altitude < 0)
                Add(MarkKind.Impact, i, Points.Count - 1,
                    system.Bodies[body].Radius);

            bool background = IsAbove(body, reference);
            double closest = Closest?.Altitude ?? double.MaxValue;
            if (!background && altitude < Math.Min(closest, influence[i]))
                Closest = new(
                    body, Math.Max(altitude, 0), SecondsAhead,
                    Points.Count - 1);
            if (altitude < 0) return true;
        }
        return false;
    }
}
