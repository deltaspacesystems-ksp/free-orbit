using System.Numerics;

namespace Kosmos;

/// <summary>
/// Kształt statku do zderzeń. Ustawia się go na gruncie na najdalej
/// wysuniętych punktach, a o budynki i skały ociera się kulami, które
/// wypełniają jego części. Dwa statki zderzają się siatkami, które widać:
/// kule i skraje każdego z nich dotykają trójkątów drugiego.
/// </summary>
sealed class Hull
{
    /// <summary>Kula w układzie statku.</summary>
    /// <param name="Center">Środek, m.</param>
    /// <param name="Radius">Promień, m.</param>
    public readonly record struct Ball(Vector3D Center, double Radius);

    /// <summary>Siatka części na swoim miejscu w statku.</summary>
    /// <param name="Model">Jej kształt.</param>
    /// <param name="Place">Początek układu części, m.</param>
    /// <param name="Rotation">Z układu części do układu statku.</param>
    public readonly record struct Shell(
        Model Model, Vector3D Place, Quaternion Rotation)
    {
        /// <summary>Z układu statku do układu części.</summary>
        public Vector3D ToPart(Vector3D spot) =>
            Turning.RotateBack(Rotation, spot - Place);

        /// <summary>Z układu części do układu statku.</summary>
        public Vector3D ToShip(Vector3D spot) =>
            Place + Turning.Rotate(Rotation, spot);
    }

    /// <summary>Wypuszczone koło podwozia.</summary>
    /// <param name="Axle">Oś w układzie statku, m.</param>
    /// <param name="Radius">Promień, m.</param>
    /// <param name="Steers">Czy skręca.</param>
    public readonly record struct Wheel(
        Vector3D Axle, double Radius, bool Steers);

    // Na każdym skrajnym punkcie siedzi mała kula, m.
    const double TipRadius = 0.1;

    const int MostBalls = 24;           // na część
    const int Around = 16, Levels = 7;  // kierunki szukania skrajów

    /// <summary>Składa kształt z części.</summary>
    /// <param name="rocket">Rakieta w obecnym stanie.</param>
    /// <param name="open">Czy część jest rozłożona.</param>
    /// <param name="models">Modele z modów.</param>
    public Hull(
        Rocket rocket, Func<PlacedPart, bool> open,
        IReadOnlyDictionary<string, Model> models)
    {
        var corners = new List<Vector3D>();
        var balls = new List<Ball>();
        var tips = new List<Ball>();
        var shells = new List<Shell>();
        var wheels = new List<Wheel>();
        foreach (PlacedPart part in rocket.Placed)
        {
            // Czasza spadochronu jest miękka, nie da się na niej stanąć.
            bool soft = part.Type.OpenDrag > 0;
            if (!models.TryGetValue(
                part.ModelNow(open(part) && !soft), out Model? model))
                continue;
            var shell = new Shell(
                model, Vector3D.From(part.Place), part.Rotation);
            Vector3D Placed(Vector3D p) => shell.ToShip(p);
            shells.Add(shell);
            // Podwozie po przełączeniu jest schowane.
            if (part.Type.Wheel is { } wheel && !open(part))
            {
                wheels.Add(new(
                    Placed(new(0, wheel[0], wheel[1])), wheel[2],
                    part.Type.Steers));
                continue;
            }
            corners.AddRange(model.Extremes.Select(Placed));
            double half = (model.Low.Y + model.High.Y) / 2.0;
            tips.AddRange(model.Extremes.Select(p => Tip(p, half))
                .Select(tip => tip with { Center = Placed(tip.Center) }));
            // Noga jest ukośna, więc wypełniłaby puste miejsce.
            if (part.Type.Kind != PartKind.Leg)
                balls.AddRange(Fill(model, part.Type.Kind).Select(
                    ball => ball with { Center = Placed(ball.Center) }));
        }
        if (corners.Count == 0) corners.AddRange(Plain(rocket.Look));
        Points = Farthest(corners);
        double middle =
            (Points.Max(p => p.Y) + Points.Min(p => p.Y)) / 2;
        Balls = [.. balls, .. Points.Select(p => Tip(p, middle))];
        Shells = [.. shells];
        Wheels = [.. wheels];
        Feelers = [.. balls, .. tips];
        if (shells.Count == 0) Feelers = Balls;
        Reach = Math.Max(
            Points.Max(point => point.Length),
            wheels.Select(wheel => wheel.Axle.Length + wheel.Radius)
                .DefaultIfEmpty(0).Max());
        Lowest = Points.Min(point => point.Y);
    }

    /// <summary>Skrajne punkty w układzie statku, m.</summary>
    public Vector3D[] Points { get; }

    /// <summary>Kule w układzie statku.</summary>
    public Ball[] Balls { get; }

    /// <summary>Siatki wszystkich części.</summary>
    public Shell[] Shells { get; }

    /// <summary>Koła, na których stoi i jedzie.</summary>
    public Wheel[] Wheels { get; }

    /// <summary>Kule, którymi statek dotyka siatek innego: wypełnienie
    /// części i ich skraje.</summary>
    public Ball[] Feelers { get; }

    /// <summary>
    /// Szuka miejsc, w których kule innego statku dotykają tego.
    /// </summary>
    /// <param name="balls">Kule tamtego.</param>
    /// <param name="toHere">Z jego układu do układu tego statku.</param>
    /// <param name="found">
    /// Dostaje miejsce na siatce i odsunięcie środka kuli od niego, oba
    /// w układzie tego statku, oraz głębokość.
    /// </param>
    public void Touch(
        Ball[] balls, Func<Vector3D, Vector3D> toHere,
        Action<Vector3D, Vector3D, double> found)
    {
        foreach (Ball ball in balls)
        {
            Vector3D center = toHere(ball.Center);
            double far = Reach + ball.Radius;
            if (Vector3D.Dot(center, center) > far * far) continue;
            foreach (Shell shell in Shells)
            {
                Vector3D own = shell.ToPart(center);
                if (!shell.Model.IsNear(own, ball.Radius)
                    || shell.Model.Touch(own, ball.Radius) is not { } spot)
                    continue;
                Vector3D there = shell.ToShip(spot), away = center - there;
                if (away != default)
                    found(there, away, ball.Radius - away.Length);
            }
            // Rakieta bez modeli nie ma siatek.
            if (Shells.Length > 0) continue;
            foreach (Ball other in Balls)
            {
                Vector3D away = center - other.Center;
                double gap = away.Length;
                if (gap == 0 || gap > ball.Radius + other.Radius) continue;
                found(
                    other.Center + away * (other.Radius / gap), away,
                    ball.Radius + other.Radius - gap);
            }
        }
    }

    /// <summary>Najdalszy punkt od podstawy, m.</summary>
    public double Reach { get; }

    /// <summary>Najniższy punkt; ujemny = pod podstawą, m.</summary>
    public double Lowest { get; }

    /// <summary>
    /// Skrajne punkty w kierunkach rozłożonych równo na kuli, bez powtórek.
    /// </summary>
    public static Vector3D[] Farthest(IReadOnlyList<Vector3D> points) =>
    [
        .. Directions
            .Select(way => points.MaxBy(p => Vector3D.Dot(p, way)))
            .Distinct(),
    ];

    static readonly Vector3D[] Directions =
    [
        .. from level in Enumerable.Range(0, Levels)
           let tilt = Math.PI * (level / (Levels - 1.0) - 0.5)
           from i in Enumerable.Range(0, Around)
           let turn = Math.Tau * i / Around
           select new Vector3D(
               Portable.Cos(tilt) * Portable.Sin(turn), Portable.Sin(tilt),
               Portable.Cos(tilt) * Portable.Cos(turn)),
    ];

    // Rząd kul wzdłuż najdłuższego boku części.
    static IEnumerable<Ball> Fill(Model model, PartKind kind)
    {
        Vector3D low = Vector3D.From(model.Low);
        Vector3D size = Vector3D.From(model.High) - low;
        double longest = Math.Max(size.X, Math.Max(size.Y, size.Z));
        Vector3D along = longest == size.Y ? new(0, 1, 0)
            : longest == size.X ? new(1, 0, 0) : new(0, 0, 1);
        Vector3D rest = size - along * longest;
        // Z dwóch pozostałych boków liczy się krótszy.
        double thin = Math.Max(rest.X, Math.Max(rest.Y, rest.Z));
        if (along.X == 0) thin = Math.Min(thin, size.X);
        if (along.Y == 0) thin = Math.Min(thin, size.Y);
        if (along.Z == 0) thin = Math.Min(thin, size.Z);
        double radius = Math.Max(thin / 2, 0.05);
        double free = Math.Max(longest - 2 * radius, 0);
        int count = Math.Min((int)Math.Ceiling(free / radius) + 1, MostBalls);
        Vector3D start = low + rest * 0.5 + along * Math.Min(
            radius, longest / 2);
        for (int i = 0; i < count; i++)
        {
            double part = count > 1 ? (double)i / (count - 1) : 0;
            // Nos zwęża się ku górze.
            double taper = kind == PartKind.Nose ? 1 - part : 1;
            yield return new(start + along * (free * part), radius * taper);
        }
    }

    // Kula przy skraju, cofnięta tak, żeby nie wystawała.
    static Ball Tip(Vector3D point, double middle)
    {
        double wide = Math.Sqrt(point.X * point.X + point.Z * point.Z);
        double kept = wide > 0 ? Math.Max(1 - TipRadius / wide, 0) : 0;
        return new(
            new(
                point.X * kept,
                point.Y + (point.Y < middle ? TipRadius : -TipRadius),
                point.Z * kept),
            TipRadius);
    }

    // Rakieta bez części: walec o jej wymiarach.
    static IEnumerable<Vector3D> Plain(RocketLook look) =>
        from i in Enumerable.Range(0, Around)
        let turn = Math.Tau * i / Around
        from height in new double[] { 0, look.Length - look.NoseLength }
        select new Vector3D(
            look.Radius * Portable.Sin(turn), height,
            look.Radius * Portable.Cos(turn));
}
