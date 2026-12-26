using System.Numerics;

namespace Kosmos;

/// <summary>
/// Kształt statku do zderzeń. Ustawia się go na gruncie na najdalej
/// wysuniętych punktach, a o budynki, skały i inne statki ociera się
/// kulami, które wypełniają jego części.
/// </summary>
sealed class Hull
{
    /// <summary>Kula w układzie statku.</summary>
    /// <param name="Center">Środek, m.</param>
    /// <param name="Radius">Promień, m.</param>
    public readonly record struct Ball(Vector3D Center, double Radius);

    // Na każdym skrajnym punkcie siedzi mała kula, m.
    const double TipRadius = 0.1;

    const int MostBalls = 14;           // na część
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
        foreach (PlacedPart part in rocket.Placed)
        {
            // Czasza spadochronu jest miękka, nie da się na niej stanąć.
            bool soft = part.Type.OpenDrag > 0;
            if (!models.TryGetValue(
                part.ModelNow(open(part) && !soft), out Model? model))
                continue;
            Vector3D Placed(Vector3D p) => Vector3D.From(part.Place)
                + Turning.Rotate(part.Rotation, p);
            corners.AddRange(model.Extremes.Select(Placed));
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
        Reach = Points.Max(point => point.Length);
        Lowest = Points.Min(point => point.Y);
    }

    /// <summary>Skrajne punkty w układzie statku, m.</summary>
    public Vector3D[] Points { get; }

    /// <summary>Kule w układzie statku.</summary>
    public Ball[] Balls { get; }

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
