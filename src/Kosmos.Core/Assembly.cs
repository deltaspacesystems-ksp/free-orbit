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
            return Wired(rocket with
            {
                Placed  = parts,
                Engines = EnginesAmong(parts),
                Source  = rocket,
            });

        // Od ostatniego, bo każdy człon wskazuje ten po nim.
        Rocket? next = null;
        for (int stage = stages; stage >= 1; stage--)
            next = Stage(rocket, parts, stage, stage == stages, next);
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
                    && (entry.Stage ?? 0) is >= 0 and <= MostStages,
                rocket, $"zła wartość przy części {entry.Part}");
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

    // Rakieta w chwili, gdy pracuje podany człon.
    static Rocket Stage(
        Rocket rocket, PlacedPart[] all, int stage, bool last, Rocket? next)
    {
        PlacedPart[] parts =
            [.. all.Where(part => part.Stage == 0 || part.Stage >= stage)];
        PlacedPart[] body = [.. parts.Where(part => part.OnAxis)];
        Require(body.Length > 0, rocket, $"człon {stage} jest pusty");
        float floor = body.Min(part => part.Place.Y);
        parts =
        [
            .. parts.Select(part => part with
            {
                Place = part.Place - new Vector3(0, floor, 0),
            }),
        ];
        PlacedPart[] working =
        [
            .. parts.Where(part => part.Stage == stage
                || last && part.Stage == 0),
        ];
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
        return Wired(new()
        {
            Name       = rocket.Name,
            About      = rocket.About,
            Parts      = rocket.Parts,
            Placed     = parts,
            Engines    = EnginesAmong(working),
            Next       = next,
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
