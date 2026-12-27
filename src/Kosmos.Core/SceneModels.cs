using System.Numerics;

namespace Kosmos;

/// <summary>
/// Zamienia statki na modele do narysowania. Trzyma też numery modeli na
/// karcie, wspólne z <see cref="Rendering.Renderer.LoadModels"/>.
/// </summary>
sealed class SceneModels
{
    // Dalej statek jest mniejszy niż piksel, jak ROCKET_VISIBLE.
    const double Visible = 5000;        // m

    // Dalej największa hala ma mniej niż kilka pikseli.
    const double SitesVisible = 80_000;     // m

    // Części, które udają rakietę podaną samymi wymiarami.
    const string PlainEngine = "silnik-kestrel";
    const string PlainTank = "zbiornik-prosty", PlainNose = "nos-ostrolukowy";

    readonly Content content;
    readonly Dictionary<string, int> numbers = [];
    readonly Dictionary<Rocket, PlacedPart[]> plain = [];
    readonly SiteGround sites;
    readonly RockField rocks = new();

    /// <param name="content">Zawartość z modów.</param>
    public SceneModels(Content content)
    {
        this.content = content;
        sites = new(content);
        foreach (string name in content.Models.Keys)
            numbers[name] = numbers.Count;
    }

    /// <summary>Tkanina otwartych spadochronów.</summary>
    public Chutes Chutes { get; } = new();

    /// <summary>Wszystkie siatki w kolejności numerów na karcie.</summary>
    public Model[] All => [.. content.Models.Values, .. Chutes.Models];

    /// <summary>Modele do rysowania w tej klatce.</summary>
    public ModelList List { get; } = new();

    /// <summary>Dodaje statki.</summary>
    /// <param name="world">Świat.</param>
    /// <param name="own">Statek gracza.</param>
    /// <param name="state">Stan do narysowania.</param>
    /// <param name="camera">Położenie kamery w świecie, m.</param>
    /// <param name="marked">Numer podświetlonej części własnego statku.
    /// </param>
    public void AddCrafts(
        World world, Craft own, InterpolatedState state, Vector3D camera,
        int? marked)
    {
        foreach (Craft craft in world.Crafts)
        {
            Vector3D place = state.Positions[craft.Slot] - camera;
            if (craft == own)
            {
                Body body = craft.Body;
                if (body.Lunar)
                {
                    Vector3D eye = camera - state.Positions[craft.Reference];
                    Vector3D local = body.AxesAt(state.Time).ToLocal(eye);
                    List.LookClosely(place, local.Length - body.Radius
                        - body.TerrainAt(local));
                }
                else List.LookClosely(place);
            }
            if (craft.Crashed || place.Length > Visible) continue;
            bool mine = craft == own;
            foreach (PlacedPart part in PartsOf(craft.Rocket))
            {
                bool cloth = AddCloth(craft, part, place, state);
                AddPart(
                    part, craft.IsOn(part) && !cloth, place,
                    state.RotationOf(craft),
                    Bent(craft, part) with
                    {
                        Scale  = 1,
                        Tint   = Vector3.One,
                        Heat   = HeatOf(craft, part),
                        Marked = mine && part.Number == marked ? 1 : 0,
                        Seed   = part.Number * 0.37f + craft.Id,
                        Own    = mine ? 1 : 0,
                    },
                    mine ? ShadowMap.Craft : ShadowMap.Site);
            }
        }
    }

    // Wychylone dysze i lotki.
    static ModelList.Instance Bent(Craft craft, PlacedPart part)
    {
        PartType type = part.Type;
        if (type.WingArea > 0)
        {
            double bend = craft.BendOf(part);
            return type.Flap >= 1
                ? new()
                {
                    Rotation = new(
                        0, 0, (float)Math.Sin(bend / 2),
                        (float)Math.Cos(bend / 2)),
                }
                : new()
                {
                    Rotation = Quaternion.Identity,
                    Pivot    = (float)type.Hinge[0],
                    Slope    = (float)type.Hinge[1],
                    Swivel   = new(-(float)Math.Tan(bend), 0),
                };
        }
        // Model stoi obrócony wokół osi rakiety, więc ukos też.
        (Vector2 lean, float twist) = craft.SwivelOf(part);
        Vector3 local = Vector3.Transform(
            new(lean.X, 0, lean.Y), Quaternion.Conjugate(part.Rotation));
        return new()
        {
            Rotation = Quaternion.Identity,
            Pivot    = type.Pivot,
            Swivel   = new(local.X, local.Z),
            Twist    = twist,
        };
    }

    // Rozwinięta tkanina; pojemnik, z którego wyszła, rysuje się dalej.
    bool AddCloth(
        Craft craft, PlacedPart part, Vector3D place, InterpolatedState state)
    {
        if (part.Type.OpenDrag == 0
            || Chutes.VerticesOf(craft, part, out int slot) is not { } mesh)
            return false;
        int number = content.Models.Count + slot;
        List.Reshaped.Add((number, mesh));
        List.Add(
            number, Chutes.Models[slot],
            place + Turning.Rotate(
                state.RotationOf(craft), Chutes.HookOf(part)),
            new()
            {
                Scale    = 1,
                Rotation = Quaternion.Identity,
                Tint     = Vector3.One,
            },
            ShadowMap.Site);
        return true;
    }

    /// <summary>Zabudowa wokół najbliższej platformy; null = nie ma jej.
    /// </summary>
    public BuiltArea? Built { get; private set; }

    /// <summary>Numer planu gruntu wokół tej platformy od 1; 0 = nie ma go.
    /// </summary>
    public int Plan { get; private set; }

    /// <summary>Dodaje budynki kosmodromów w pobliżu kamery.</summary>
    /// <param name="world">Świat.</param>
    /// <param name="state">Stan do narysowania.</param>
    /// <param name="camera">Położenie kamery w świecie, m.</param>
    public void AddSites(
        World world, InterpolatedState state, Vector3D camera)
    {
        (Built, Plan) = (null, 0);
        double nearest = SitesVisible;
        Body[] bodies = world.System.Bodies;
        for (int i = 0; i < bodies.Length; i++)
        {
            Body body = bodies[i];
            Vector3D center = state.Positions[i] - camera;
            if (center.Length > body.Radius + SitesVisible) continue;
            BodyAxes axes = body.AxesAt(state.Time);
            foreach (LaunchSite spot in body.LaunchSites)
            {
                if (spot.Complex == null) continue;
                Vector3D pad = center + axes.ToWorld(spot.Direction)
                    * (body.Radius + body.LevelOf(spot));
                if (pad.Length > SitesVisible) continue;
                foreach (StandingBuilding building
                    in sites.BuildingsOf(body, spot))
                    AddBuilding(building, axes, center);
                if (pad.Length >= nearest) continue;
                nearest = pad.Length;
                Built = sites.AreaOf(body, spot);
                Plan = PlanOf(spot.Complex);
            }
            if (body.Relief is { Rocks: > 0 })
                AddRocks(body, axes, center);
        }
    }

    int PlanOf(string complex) =>
        content.Sites[complex.ToLowerInvariant()].Plan is { } name
            ? 1 + content.Plans.IndexOf(name.ToLowerInvariant()) : 0;

    void AddRocks(Body body, in BodyAxes axes, Vector3D center)
    {
        Vector3D local = axes.ToLocal(-center);
        BuiltArea? built = Built;
        bool Free(Vector3D q) => built?.Covers(q * local.Length) != true;
        foreach (RockField.Rock rock in rocks.Around(body, local, Free))
        {
            double away = (rock.Place - local).Length;
            // Z daleka głaz wyrasta z gruntu, zamiast nagle się pojawić.
            double grown =
                Math.Clamp((1 - away / rock.Reach) / 0.25, 0, 1);
            if (grown == 0) continue;
            Vector3D along = axes.ToWorld(rock.Along);
            Vector3D up = axes.ToWorld(rock.Up);
            AddModel(
                $"glaz-{rock.Shape}", center + axes.ToWorld(rock.Place),
                new()
                {
                    Scale    = rock.Size * (float)grown,
                    Rotation = Turning.FromAxes(
                        along, up, Vector3D.Cross(along, up)),
                    // Szary pył osiada też na bazalcie.
                    Tint     = body.Lunar
                        ? new(1.13f, 1.24f, 1.42f) : Vector3.One,
                    Seed     = rock.Size,
                },
                ShadowMap.Near);
        }
    }

    void AddBuilding(
        in StandingBuilding building, in BodyAxes axes, Vector3D center)
    {
        Vector3D along = axes.ToWorld(building.Along);
        Vector3D up = axes.ToWorld(building.Up);
        AddModel(
            building.Model, center + axes.ToWorld(building.Place),
            new()
            {
                Scale    = building.Scale,
                Rotation = Turning.FromAxes(
                    along, up, Vector3D.Cross(along, up)),
                Tint     = building.Tint,
                Seed     = building.Seed,
            },
            ShadowMap.Site);
    }

    /// <summary>Która część rakiety jest na tym promieniu.</summary>
    /// <param name="craft">Statek.</param>
    /// <param name="state">Stan, w którym jest rysowany.</param>
    /// <param name="eye">Kamera w świecie, m.</param>
    /// <param name="ray">Kierunek promienia, długości 1.</param>
    public PlacedPart? PartAt(
        Craft craft, InterpolatedState state, Vector3D eye, Vector3D ray)
    {
        Quaternion rotation = state.RotationOf(craft);
        Vector3 from = Turning.RotateBack(
            rotation, eye - state.Positions[craft.Slot]).ToSingle();
        Vector3 along = Turning.RotateBack(rotation, ray).ToSingle();
        PlacedPart? found = null;
        float nearest = float.MaxValue;
        foreach (PlacedPart part in PartsOf(craft.Rocket))
        {
            if (!content.Models.TryGetValue(
                part.ModelNow(craft.IsOn(part)), out Model? model)) continue;
            Quaternion back = Quaternion.Conjugate(part.Rotation);
            float? hit = model.Hit(
                Vector3.Transform(from - part.Place, back),
                Vector3.Transform(along, back));
            if (hit < nearest) (found, nearest) = (part, hit.Value);
        }
        return found;
    }

    /// <summary>Części rakiety, także tej podanej samymi wymiarami.
    /// </summary>
    public PlacedPart[] PartsOf(Rocket rocket)
    {
        if (rocket.Placed.Length > 0) return rocket.Placed;
        if (!plain.TryGetValue(rocket, out PlacedPart[]? parts))
            plain[rocket] = parts = Plain(rocket.Look);
        return parts;
    }

    // Czoło, które zbiera powietrze, żarzy się pierwsze.
    static float HeatOf(Craft craft, PlacedPart part)
    {
        double along = Vector3D.Dot(craft.Nose, craft.AirVelocity.Unit);
        double height = (part.Place.Y + part.Type.Length / 2)
            / Math.Max(craft.Rocket.Look.Length, 1);
        double front = along >= 0 ? height : 1 - height;
        return (float)(craft.SkinTemperature
            * (0.55 + 0.45 * Math.Clamp(front, 0, 1)));
    }

    /// <summary>Dodaje jedną część na jej miejscu.</summary>
    /// <param name="part">Część w układzie rakiety.</param>
    /// <param name="open">Czy pokazać model po włączeniu.</param>
    /// <param name="place">Podstawa rakiety względem kamery, m.</param>
    /// <param name="rotation">Obrót rakiety.</param>
    /// <param name="instance">
    /// Reszta opisu modelu; obrót to wychylenie w układzie części.
    /// </param>
    /// <param name="shadow">Na którą mapę cieni trafia.</param>
    public void AddPart(
        PlacedPart part, bool open, Vector3D place, Quaternion rotation,
        ModelList.Instance instance, ShadowMap shadow)
    {
        instance.Rotation = rotation * part.Rotation * instance.Rotation;
        AddModel(
            part.ModelNow(open),
            place + Turning.Rotate(rotation, Vector3D.From(part.Place)),
            instance, shadow);
    }

    /// <summary>Dodaje model o podanej nazwie; nieznany pomija.</summary>
    public void AddModel(
        string name, Vector3D place, in ModelList.Instance instance,
        ShadowMap shadow)
    {
        name = name.ToLowerInvariant();
        if (numbers.TryGetValue(name, out int number))
            List.Add(number, content.Models[name], place, instance, shadow);
    }

    // shortcut: rakieta bez listy części dostaje zbiorniki jednej średnicy
    // i nie skaluje ich do swoich wymiarów; stare mody mają dopisać "parts".
    PlacedPart[] Plain(RocketLook look)
    {
        var parts = new List<PlacedPart>();
        double top = 0;
        void Stack(string id)
        {
            if (!content.Parts.TryGetValue(id, out PartType? type)) return;
            parts.Add(new(
                parts.Count, id, type, new(0, (float)top, 0), 0, 1, 1));
            top += type.Length;
        }
        Stack(PlainEngine);
        double nose = look.Length - look.NoseLength;
        do Stack(PlainTank);
        while (top < nose && parts.Count is > 1 and < 40);
        Stack(PlainNose);
        return [.. parts];
    }
}
