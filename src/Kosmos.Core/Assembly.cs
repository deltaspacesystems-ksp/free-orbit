using System.Numerics;

namespace Kosmos;

/// <summary>
/// Składa rakietę z części: układa je i liczy z nich masy, ciąg i kształt
/// dla każdego członu po kolei.
/// </summary>
static class Assembly
{
    /// <summary>Limit części w jednej rakiecie; bity w CraftInput.</summary>
    public const int MostParts = 128;

    /// <summary>Limit członów.</summary>
    public const int MostStages = 8;

    const double StandardGravity = 9.80665;     // m/s²

    // Opór smukłej rakiety w stosunku do jej przekroju.
    const double DragCoefficient = 0.3;

    /// <summary>
    /// Rakieta z policzonymi członami. Pola masy i ciągu podane w pliku
    /// zostają, gdy rakieta ma jeden człon.
    /// </summary>
    /// <param name="rocket">Dane z pliku.</param>
    /// <param name="types">Wszystkie części.</param>
    /// <exception cref="InvalidDataException">
    /// Takiej rakiety nie da się złożyć.
    /// </exception>
    public static Rocket Build(
        Rocket rocket, IReadOnlyDictionary<string, PartType> types)
    {
        // Mod składa od nowa także rakiety, które już są złożone.
        rocket = rocket.Source ?? rocket;
        if (rocket.Parts.Length == 0)
        {
            Require(rocket.Look != null, rocket, "brak \"parts\" i \"look\"");
            return rocket;
        }
        PlacedPart[] parts = [.. Place(rocket, types)];
        Require(
            parts.Length <= MostParts, rocket,
            $"za dużo części, limit to {MostParts}");
        int stages = Math.Max(parts.Max(part => part.Stage), 1);
        Require(
            stages <= MostStages, rocket,
            $"za dużo członów, limit to {MostStages}");
        bool own = rocket.Look != null;
        Require(
            !own || stages == 1, rocket,
            "\"look\" nie łączy się z członami, wystarczą \"parts\"");
        if (own)
            return Finished(rocket with
            {
                Placed  = parts,
                Engines = EnginesAmong(parts),
                Source  = rocket,
            });

        // Od ostatniego, bo każdy człon wskazuje ten po nim.
        Rocket? next = null;
        for (int stage = stages; stage >= 1; stage--)
        {
            bool last = stage == stages;
            next = Stage(
                rocket,
                [.. parts.Where(p => p.Stage == 0 || p.Stage >= stage)],
                part => part.Stage == stage || last && part.Stage == 0,
                next,
                last ? [] : [.. Spent(rocket, parts, stage)]);
        }
        return next!;
    }

    static IEnumerable<PlacedPart> Place(
        Rocket rocket, IReadOnlyDictionary<string, PartType> types)
    {
        double top = 0, bottom = 0;
        int stage = 1, number = 0;
        foreach (PartEntry entry in rocket.Parts)
        {
            Require(
                types.TryGetValue(
                    entry.Part.ToLowerInvariant(), out PartType? type),
                rocket, $"nie ma części parts/{entry.Part}.json");
            Require(
                entry.Copies is >= 0 and <= 32
                    && entry.Ring is >= 0 and <= 100
                    && Math.Abs(entry.Turn) <= 360
                    && Math.Abs(entry.Up ?? 0) <= 500
                    && (entry.Limit ?? 1) is >= 0.05 and <= 1
                    && (entry.Stage ?? 0) is >= 0 and <= MostStages,
                rocket, $"zła wartość przy części {entry.Part}");
            if (entry.Limit is { } limit)
                type = type! with { Thrust = type.Thrust * limit };
            stage = entry.Stage ?? stage;
            double height = entry.Up is { } up ? bottom + up : top;
            int copies = Math.Max(entry.Copies, 1);
            for (int i = 0; i < copies; i++)
            {
                double angle = double.DegreesToRadians(entry.Turn)
                    + Math.Tau * i / copies;
                yield return new(
                    number++, entry.Part.ToLowerInvariant(), type!,
                    new(
                        (float)(Portable.Sin(angle) * entry.Ring),
                        (float)height,
                        (float)(Portable.Cos(angle) * entry.Ring)),
                    (float)angle, stage);
            }
            if (entry.Up == null)
                (bottom, top) = (height, height + type!.Length);
        }
    }

    // Odrzucony człon jako osobne rakiety; puste = nic nie odpada. Kadłub
    // trzyma wszystko, co na nim wisi, a bez niego każda boczna rakieta
    // odpada osobno, razem z częściami, które ma najbliżej.
    static IEnumerable<Rocket> Spent(
        Rocket rocket, PlacedPart[] all, int stage)
    {
        PlacedPart[] parts = [.. all.Where(part => part.Stage == stage)];
        PlacedPart[] hulls = [.. parts.Where(part => part.Type.Radius > 0)];
        if (hulls.Length == 0) return [];
        if (hulls.Any(part => part.OnAxis))
            return [Stage(rocket, parts, _ => true, null, [])];
        static Vector3 AxisOf(PlacedPart part) =>
            part.Place with { Y = 0 };
        // Części jedna nad drugą to jedna rakieta.
        var axes = new List<Vector3>();
        foreach (Vector3 axis in hulls.Select(AxisOf))
            if (!axes.Exists(other => Gap(axis, other) < 0.01f))
                axes.Add(axis);
        return axes.Select(axis => Stage(
            rocket,
            [
                .. parts
                    .Where(part =>
                        axes.MinBy(a => Gap(AxisOf(part), a)) == axis)
                    .Select(part =>
                        part with { Place = part.Place - axis }),
            ],
            _ => true, null, []) with { Aside = Vector3D.From(axis) });
    }

    // Kwadrat odległości; Vector3.Distance liczy inaczej z FMA i bez.
    static float Gap(Vector3 a, Vector3 b)
    {
        float x = a.X - b.X, z = a.Z - b.Z;
        return x * x + z * z;
    }

    // Rakieta z podanych części w chwili, gdy pracują te z works.
    static Rocket Stage(
        Rocket rocket, PlacedPart[] parts, Predicate<PlacedPart> works,
        Rocket? next, Rocket[] spent)
    {
        PlacedPart[] body = [.. parts.Where(part => part.OnAxis)];
        if (body.Length == 0)
            body = [.. parts.Where(part => part.Type.Radius > 0)];
        Require(body.Length > 0, rocket, "jeden z członów jest pusty");
        float floor = body.Min(part => part.Place.Y);
        parts =
        [
            .. parts.Select(part => part with
            {
                Place = part.Place - new Vector3(0, floor, 0),
            }),
        ];
        PlacedPart[] working = [.. parts.Where(part => works(part))];
        double thrust = working.Sum(part => part.Type.Thrust);
        double flow = working
            .Where(part => part.Type.Thrust > 0)
            .Sum(part => part.Type.Thrust / part.Type.Isp);
        double fuel = working.Sum(part => part.Type.Fuel);
        double Weight(PlacedPart part) => part.Type.Mass
            + (working.Contains(part) ? 0 : part.Type.Fuel);
        double dry = parts.Sum(Weight);
        double length = body.Max(part => part.Top) - floor;
        double radius = parts.Max(part => part.Type.Radius);
        Require(
            length > 0 && radius > 0, rocket, "brak części z kadłubem");
        PlacedPart top = body.MaxBy(part => part.Top)!;
        PlacedPart[] tanks = [.. working.Where(part => part.Type.Fuel > 0)];
        double fuelBottom = tanks
            .Select(part => (double)part.Place.Y).DefaultIfEmpty(0).Min();
        double fuelTop = tanks
            .Select(part => part.Top)
            .DefaultIfEmpty(1).Max();
        double nose = Math.Clamp(top.Type.Length, 0.1, 0.5 * length);
        return Finished(new()
        {
            Name       = rocket.Name,
            About      = rocket.About,
            Parts      = rocket.Parts,
            Placed     = parts,
            Engines    = EnginesAmong(working),
            Next       = next,
            Spent      = spent,
            Source     = rocket,
            Floor      = floor,
            DryMass    = dry,
            FuelMass   = fuel,
            Thrust     = thrust,
            Isp        = thrust > 0 ? thrust / flow : 1,
            DragArea   = DragCoefficient * Math.PI * radius * radius,
            WingArea   = parts.Sum(part => part.Type.WingArea),
            HeatLimit  = parts.MinBy(part => part.Place.Y)!.Type.HeatLimit,
            DryCenter  = Math.Clamp(
                parts.Sum(part => Weight(part)
                    * (part.Place.Y + part.Type.Length / 2)) / dry / length,
                0.05, 0.95),
            Solid      = SolidAmong(working),
            FuelBottom = fuelBottom,
            FuelLength = fuelTop - fuelBottom,
            Look       = new()
            {
                Radius     = (float)radius,
                NoseLength = (float)nose,
                TankLength = (float)Math.Max(
                    length - nose - RocketLook.NozzleLength * radius, 0.1),
                FinSpan    =
                    (float)parts.Max(part => part.Type.FinSpan),
                Body       = Color.White,
                Accent     = Color.White,
            },
        });
    }

    static Motor SolidAmong(PlacedPart[] working)
    {
        PartType[] solid =
        [
            .. working.Select(part => part.Type).Where(type => type.Solid),
        ];
        double thrust = solid.Sum(type => type.Thrust);
        return solid.Length == 0 ? default : new(
            solid.Sum(type => type.Fuel), thrust,
            StandardGravity * thrust
                / solid.Sum(type => type.Thrust / type.Isp),
            solid.Sum(type => type.Thrust * type.GimbalSine));
    }

    static Rocket Finished(Rocket rocket) => Wired(Swivelled(rocket));

    // Zbiera wychylenia wszystkich dysz w jedno.
    static Rocket Swivelled(Rocket rocket)
    {
        double Aside(PlacedPart engine) =>
            engine.Type.Thrust * engine.Type.GimbalSine;
        double all = rocket.Engines.Sum(engine => engine.Type.Thrust);
        double aside = rocket.Engines.Sum(Aside);
        return rocket with
        {
            GimbalShare  = all > 0 ? aside / all : 0,
            GimbalHeight = aside > 0
                ? rocket.Engines.Sum(e => Aside(e) * e.Place.Y) / aside : 0,
        };
    }

    // Łączy części w jedną instalację elektryczną.
    // shortcut: akumulatory o różnych napięciach działają jak jeden
    // o najwyższym; w statku robią to przetwornice, tu bez strat.
    static Rocket Wired(Rocket rocket)
    {
        PlacedPart[] parts =
        [
            .. rocket.Placed.Where(part =>
                part.Type.Power != 0 || part.Type.Charge > 0),
        ];
        // Sama antena na rakiecie bez źródła prądu nie może jej uziemić:
        // komputer lotu ma zawsze własną małą baterię.
        if (!parts.Any(part => part.Type.Charge > 0 || part.Type.Power > 0))
            parts = [];
        return rocket with
        {
            PoweredParts = parts,
            HasPanels    = parts.Any(p => p.Type.Kind == PartKind.Solar),
            Battery      = new(
                parts.Sum(part => part.Type.Charge * 1000),
                parts.Select(part => part.Type.Volts)
                    .DefaultIfEmpty(0).Max()),
        };
    }

    static PlacedPart[] EnginesAmong(PlacedPart[] parts) =>
    [
        .. parts.Where(part => part.Type is { Thrust: > 0, Exit: > 0 })
            .OrderByDescending(part => part.Type.Thrust),
    ];

    static void Require(bool condition, Rocket rocket, string message)
    {
        if (!condition)
            throw new InvalidDataException($"{rocket.Name}: {message}");
    }
}
