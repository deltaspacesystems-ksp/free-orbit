using System.Numerics;
using System.Runtime.CompilerServices;

#pragma warning disable CS0169 // puste pola trzymają układ GLSL

namespace Kosmos;

/// <summary>
/// Dane jednej klatki dla scene.frag. Kolejność i znaczenie pól jak w bloku
/// Scene w common.glsl.
/// </summary>
struct SceneData
{
    public Vector3 Right;
    public float TanX;
    public Vector3 Up;
    public float TanY;
    public Vector3 Rocket;
    public float Flame;
    public Quaternion Rotation;
    public Vector3 StarColor;
    public float StarAngle;
    public Vector3 Paint;
    public float HullRadius;
    public Vector3 Accent;
    public float FinSpan;
    public float TankLength;
    public float NoseLength;
    public float WingSpan;
    public float WingChord;
    public float CrashAge;
    public float Clock;
    public float PixelAngle;
    public int CloudSteps;
    public Vector3 PastRight;
    public int BodyCount;
    public Vector3 PastUp;
    public int SmokeCount;
    public Vector3 Moved;
    public float PlumeExit;
    public Vector3 SmokeAnchor;
    public float FireRed;
    public float FireGreen;
    public float PlumeLength;
    public float FireBlue;
    public float FirstFlow;
    public float FlowCount;
    public float PlumeHeight;
    public float Skin;
    public float Plasma;
    public Vector3 AirFlow;
    public float ThinAir;
    public float WakePhase;
    /// <summary>Połowa boku <see cref="BuiltUp"/>, m; 0 = nie ma jej.
    /// </summary>
    public float BuiltHalf;
    /// <summary>1 = rosną drzewa, 0 = wyłączone.</summary>
    public float Trees;
    /// <summary>Numer planu gruntu wokół platformy od 1; 0 = nie ma.
    /// </summary>
    public float Plan;
    public BodyArray Bodies;
    public SkyArray Sky;
    public BuiltArea.Rows BuiltUp;

    // Po tylu metrach powtarza się drobny wzór gruntu, jak w common.glsl.
    const double DetailPeriod = 24_000;

    // Po tylu godzinach szum pogody wraca do tego samego miejsca.
    const double WeatherPeriod = 1000;

    /// <summary>Rodzaje ciał, jak stałe w common.glsl.</summary>
    public enum BodyKind
    {
        Plain,
        Star,
        WithLaunchPad,
    }

    /// <summary>Jedno ciało, jak struktura Body w common.glsl.</summary>
    public struct BodyData
    {
        public Vector3 Up;
        public float Altitude;
        public float Radius;
        public float AtmosphereTop;
        public float ScaleHeight;
        public BodyKind Kind;
        public Vector3 Scatter;
        public float Haze;
        public float CloudBottom;
        public float CloudTop;
        public float CloudCoverage;
        public float CloudExtinction;
        public Vector3 ToStar;
        public float WindAngle;
        public Vector3 Lowland;
        public float Seed;
        public Vector3 Highland;
        public float LandBias;
        public Vector3 ShallowWater;
        public float IceFrom;
        public Vector3 DeepWater;
        public float Ozone;
        public Vector3 Ice;
        public float Cirrus;
        public Vector3 Meridian;
        public float HighestGround;
        public Vector3 Pole;
        public int Map;
        public Vector3 Anchor;
        public float LowestGround;
        public Vector3 Pad;
        public float GroundRange;
        public float CloudBands;
        public float HasLights;
        public float Forecast;
        public float WeatherAge;
        public float SkyKnown;
        public int Ground;  // 3 = regolit Księżyca, poza GroundKind
        public float RingInner;
        public float RingOuter;
        public Vector3 RingSpot;
        public float RingDrift;
        public int RingRow;
        public float RingReach;
        public float RingThickness;
        public float RingTurn;
        public Vector3 DeckColor;
        public float DeckDepth;
        public Vector3 DustColor;
        public float DustStorm;
        public float CirrusSouth;
        public float CirrusNorth;
        public float MistAt;
        public float MistDepth;
        public Vector3 SpotAt;
        public float SpotWidth;
        public Vector3 SpotTint;
        public float SpotHeight;
        public float SpotThunder;
        public float Jet;
        public float ThunderFrom;
        public float ThunderTo;
        public float ThunderShare;
        public float GasContrast;
        // Shader zaczyna trójki co 16 B i co tyle liczy też ciała.
        public float Craters;
        public float Hills;
        public Vector3 MapTint;
        public float PadClear;
        public Vector3 PadAt;
        public float PadLevel;
    }

    /// <summary>Tabela <see cref="SkyLight"/> najbliższego ciała.</summary>
    [InlineArray(2 * SkyLight.Suns * SkyLight.Heights)]
    public struct SkyArray
    {
        Vector4 first;
    }

    [InlineArray(Content.MaxShown)]
    public struct BodyArray
    {
        BodyData first;
    }

    /// <summary>To, czego nie ma ani w świecie, ani w kamerze.</summary>
    /// <param name="CrashAge">Sekundy od rozbicia.</param>
    /// <param name="Clock">Czas do animacji płomienia, s.</param>
    /// <param name="PixelAngle">Kąt widzenia jednego piksela.</param>
    /// <param name="CloudSteps">Próbki na promień w chmurach.</param>
    /// <param name="Past">
    /// Kierunki na ekranie w poprzedniej klatce, obrócone razem z ciałem.
    /// </param>
    /// <param name="Moved">
    /// O ile kamera przesunęła się od niej względem ciała, m.
    /// </param>
    /// <param name="Fire">Ogień wszystkich silników razem.</param>
    /// <param name="Flows">Ile silników opisuje blok Fleet.</param>
    /// <param name="Reentry">Rozżarzone powietrze.</param>
    /// <param name="Forecast">
    /// Pogoda wokół platformy startowej, z ChangingWeather.
    /// </param>
    /// <param name="SmokeCount">Liczba węzłów smugi dymu.</param>
    /// <param name="SmokeAnchor">
    /// Kamera względem początku smugi, m.
    /// </param>
    /// <param name="WakePhase">Patrz <see cref="WakeFlow.Shift"/>.</param>
    public readonly record struct Effects(
        float CrashAge,
        float Clock,
        float PixelAngle,
        int CloudSteps,
        (Vector3D Right, Vector3D Up) Past,
        Vector3 Moved,
        Flames.Fire Fire,
        int Flows,
        Reentry Reentry,
        float Forecast,
        int SmokeCount,
        Vector3 SmokeAnchor,
        float WakePhase);

    /// <summary>Opisuje świat widziany z podanej kamery.</summary>
    /// <param name="world">Świat gry.</param>
    /// <param name="craft">Statek gracza.</param>
    /// <param name="state">Położenia między taktami.</param>
    /// <param name="view">Kamera.</param>
    /// <param name="effects">To, czego nie ma w świecie.</param>
    /// <param name="mapNumber">
    /// Numer map powierzchni na karcie albo -1, gdy ich tam nie ma.
    /// </param>
    public static SceneData Describe(
        World world,
        Craft craft,
        InterpolatedState state,
        in View view,
        in Effects effects,
        Func<Surface?, int> mapNumber)
    {
        Body[] bodies = world.System.Bodies;
        int star = Array.FindIndex(bodies, body => body.Light != null);
        Vector3D starPosition = state.Positions[star];
        double starAngle = bodies[star].Radius
            / (starPosition - view.Position).Length;

        RocketLook look = craft.Rocket.Look;
        var scene = new SceneData
        {
            Right      = view.Right.ToSingle(),
            TanX       = view.TanX,
            Up         = view.Up.ToSingle(),
            TanY       = view.TanY,
            Rocket     = view.FromRocket.ToSingle(),
            Flame      = Flames.Level(craft),
            Rotation   = state.RotationOf(craft),
            StarColor  = bodies[star].Light!.Value.Linear,
            StarAngle  = (float)starAngle,
            Paint      = look.Body.Linear,
            HullRadius = look.Radius,
            Accent     = look.Accent.Linear,
            FinSpan    = look.FinSpan,
            TankLength = look.TankLength,
            NoseLength = look.NoseLength,
            WingSpan   = look.WingSpan,
            WingChord  = look.WingChord,
            CrashAge   = craft.Crashed ? effects.CrashAge : -1,
            Clock      = effects.Clock,
            PixelAngle = effects.PixelAngle,
            CloudSteps = effects.CloudSteps,
            PlumeHeight = (float)craft.Height,
            BodyCount  = Math.Min(bodies.Length, Content.MaxShown),
        };
        Add(ref scene, effects);

        Span<int> order = stackalloc int[bodies.Length];
        SortLargestFirst(order, bodies, state.Positions, view.Position);
        order = order[..scene.BodyCount];
        SortFarthestFirst(order, state.Positions, view.Position);
        for (int slot = 0; slot < order.Length; slot++)
        {
            Vector3D center = state.Positions[order[slot]];
            scene.Bodies[slot] = Describe(
                bodies[order[slot]],
                view.Position - center,
                (starPosition - center).Unit,
                state.Time) with
            {
                Map = mapNumber(bodies[order[slot]].Surface),
                Forecast = HasPad(bodies[order[slot]])
                    ? effects.Forecast
                    : 0,
            };
            AddDust(
                ref scene.Bodies[slot], bodies[order[slot]], state.Time);
        }
        if (bodies[order[^1]] is { Atmosphere: not null } nearest)
        {
            scene.Bodies[order.Length - 1].SkyKnown = 1;
            SkyLight.Of(nearest, scene.Bodies[order.Length - 1].DustStorm)
                .Table.CopyTo(scene.Sky);
        }
        return scene;
    }

    static void Add(ref SceneData scene, in Effects effects)
    {
        scene.PastRight    = effects.Past.Right.ToSingle();
        scene.PastUp       = effects.Past.Up.ToSingle();
        scene.Moved        = effects.Moved;
        scene.SmokeCount   = effects.SmokeCount;
        scene.SmokeAnchor  = effects.SmokeAnchor;
        scene.PlumeExit    = effects.Fire.Exit;
        scene.PlumeLength  = effects.Fire.Length;
        scene.FireRed      = effects.Fire.Color.X;
        scene.FireGreen    = effects.Fire.Color.Y;
        scene.FireBlue     = effects.Fire.Color.Z;
        scene.FirstFlow    = 0;     // Fleet opisuje najpierw własne
        scene.FlowCount    = effects.Flows;
        scene.Skin         = effects.Reentry.Skin;
        scene.Plasma       = effects.Reentry.Plasma;
        scene.AirFlow      = effects.Reentry.AirFlow;
        scene.ThinAir      = effects.Reentry.ThinAir;
        scene.WakePhase    = effects.WakePhase;
    }

    // Shader rysuje ciała po kolei, więc bliższe muszą zakryć dalsze.
    static void SortFarthestFirst(
        Span<int> order, ReadOnlySpan<Vector3D> positions, Vector3D camera)
    {
        Span<double> nearness = stackalloc double[order.Length];
        for (int i = 0; i < order.Length; i++)
            nearness[i] = -(positions[order[i]] - camera).Length;
        nearness.Sort(order);
    }

    /// <summary>
    /// Numery ciał od tego, które zajmuje najwięcej ekranu.
    /// </summary>
    /// <param name="order">Wynik; tyle miejsc, ile jest ciał.</param>
    /// <param name="bodies">Ciała układu.</param>
    /// <param name="positions">Ich położenia, m.</param>
    /// <param name="camera">Położenie kamery, m.</param>
    public static void SortLargestFirst(
        Span<int> order,
        Body[] bodies,
        ReadOnlySpan<Vector3D> positions,
        Vector3D camera)
    {
        Span<double> smallness = stackalloc double[order.Length];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
            smallness[i] =
                (positions[i] - camera).Length / bodies[i].Radius;
        }
        smallness.Sort(order);
    }

    // Numer 3 istnieje tylko w shaderze. Nie zmienia danych moda.
    internal static int ShaderGround(Body body) =>
        body.Lunar ? 3 : (int)body.Ground;

    static BodyData Describe(
        Body body, Vector3D camera, Vector3D toStar, double time)
    {
        BodyAxes axes = body.AxesAt(time);
        var data = new BodyData
        {
            Up          = camera.Unit.ToSingle(),
            Altitude    = (float)(camera.Length - body.Radius),
            Radius      = (float)body.Radius,
            ScaleHeight = 1000,             // byle nie zero, bo dzieli
            Kind        = body switch
            {
                { Light: not null } => BodyKind.Star,
                _ when HasPad(body) => BodyKind.WithLaunchPad,
                _ => BodyKind.Plain,
            },
            ToStar      = toStar.ToSingle(),
            Meridian    = axes.Meridian.ToSingle(),
            Pole        = (-axes.South).ToSingle(),
            Anchor      = Wrapped(
                axes.ToLocal(camera).Unit * body.Radius).ToSingle(),
            Ground      = ShaderGround(body),
            DustColor   = Vector3.One,
            DustStorm   = -1,
        };
        AddPad(ref data, body, axes, camera);
        if (body.Relief is { } relief)
            (data.Craters, data.Hills, data.HighestGround) =
                (relief.Craters, relief.Hills, (float)body.HighestGround);
        if (body.Rings is { } rings)
        {
            data.RingInner = (float)rings.Inner;
            data.RingOuter = (float)rings.Outer;
            data.RingThickness = (float)rings.Thickness;
            var spot = RingSpot.At(camera, -axes.South, body.Mu, time);
            data.RingSpot = new(
                (float)spot.Across, (float)spot.Along, (float)spot.Above);
            data.RingDrift = (float)spot.Drift;
            data.RingRow   = spot.RowNumber;
            data.RingReach = (float)spot.Reach;
            data.RingTurn  =
                (float)(time / RingRockTurn % 1 * Math.Tau);
        }
        if (body.Surface is { } surface)
            Add(ref data, surface, body.Color);
        if (body.Look is { } look) Add(ref data, look);
        if (body.Gas is { } gas)
            (data.CloudTop, data.CloudBottom, data.LowestGround,
                    data.DeckDepth) =
                (gas.CloudTop, gas.CloudBottom, gas.Floor, gas.Depth);
        if (body.Gas?.Storms is { } storms) Add(ref data, storms);
        if (body.Deck is { } deck)
            (data.CloudTop, data.CloudBottom, data.DeckDepth,
                    data.DeckColor) =
                (deck.Top, deck.Bottom, deck.Depth, deck.Color.Linear);
        if (body.Clouds is { } clouds) Add(ref data, clouds);
        if (body.Atmosphere is { } air)
        {
            Add(ref data, air);
            double angle = air.Wind * time / body.Radius;
            data.WindAngle = (float)(angle % Math.Tau);
            data.WeatherAge = (float)(time / 3600 % WeatherPeriod);
        }
        return data;
    }

    // Najwolniejsza skała w pierścieniach obraca się raz na tyle sekund.
    const double RingRockTurn = 900;

    static Vector3D Wrapped(Vector3D v) => new(
        v.X % DetailPeriod, v.Y % DetailPeriod, v.Z % DetailPeriod);

    // Burzę pyłową przynosi pora roku albo burzowa prognoza.
    static void AddDust(ref BodyData data, Body body, double time)
    {
        if (body.Atmosphere?.Dust is not { } dust) return;
        float foretold = Math.Clamp(
            data.Forecast - (float)Forecast.Rain, 0, 1);
        data.DustStorm = dust.Storms is { } storms
            ? Math.Max(storms.At(time), foretold) : 0;
        data.DustColor = dust.Color.Linear;
        data.Scatter = new(
            dust.DepthIn(data.DustStorm) / data.ScaleHeight);
    }

    static bool HasPad(Body body) =>
        Array.Exists(body.LaunchSites, site => site.Orbit <= 0);

    // Platforma najbliższa kamery i wyrównany teren wokół niej.
    static void AddPad(
        ref BodyData data, Body body, in BodyAxes axes, Vector3D camera)
    {
        data.Pad = (-camera).ToSingle();
        double shortest = double.MaxValue;
        foreach (LaunchSite site in body.LaunchSites)
        {
            if (site.Orbit > 0 || site.Runway != null) continue;
            Vector3D spot = site.Direction;
            double level = body.LevelOf(site);
            Vector3D pad = axes.ToWorld(spot) * (body.Radius + level)
                - camera;
            if (pad.Length >= shortest) continue;
            shortest = pad.Length;
            (data.Pad, data.PadAt, data.PadLevel, data.PadClear) =
                (pad.ToSingle(), spot.ToSingle(), (float)level,
                    (float)site.Clear);
        }
    }

    static void Add(ref BodyData data, Surface surface, Color? wanted)
    {
        // Zanim mapy trafią na kartę, ciało ma jeden, średni kolor.
        // Potem ten kolor mówi, jaka ma być średnia mapy.
        Vector3 average = surface.Color.Average;
        data.Lowland = data.Highland = wanted?.Linear ?? average;
        data.MapTint =
            data.Lowland / Vector3.Max(average, new Vector3(1e-3f));
        (data.LandBias, data.IceFrom) = (1, 2);
        data.HasLights = surface.Lights == null ? 0 : 1;
        if (surface.Height is not { } height) return;
        data.HighestGround = Math.Max(
            data.HighestGround, (float)height.Highest);
        data.LowestGround  = height.Low;
        data.GroundRange   = height.Range;
    }

    static void Add(ref BodyData data, BodyLook look)
    {
        data.Lowland      = look.Lowland.Linear;
        data.Seed         = look.Seed;
        data.Highland     = look.Highland.Linear;
        data.LandBias     = look.LandBias;
        data.ShallowWater = look.ShallowWater.Linear;
        data.IceFrom      = look.IceFrom;
        data.DeepWater    = look.DeepWater.Linear;
        data.Ice          = look.Ice.Linear;
    }

    static void Add(ref BodyData data, GasStorms storms)
    {
        data.Jet          = storms.Jet;
        data.ThunderFrom  = float.DegreesToRadians(storms.ThunderFrom);
        data.ThunderTo    = float.DegreesToRadians(storms.ThunderTo);
        data.ThunderShare = storms.ThunderShare;
        data.GasContrast  = storms.Contrast;
        if (storms.Spot is not { } spot) return;
        data.SpotAt      = spot.Direction.ToSingle();
        data.SpotWidth   = spot.Width;
        data.SpotHeight  = spot.Height;
        data.SpotTint    = spot.Tint.Linear;
        data.SpotThunder = spot.Thunder;
    }

    static void Add(ref BodyData data, Clouds clouds)
    {
        data.CloudBottom     = clouds.Bottom;
        data.CloudTop        = clouds.Top;
        data.CloudCoverage   = clouds.Coverage;
        data.CloudExtinction = clouds.Extinction;
        data.Cirrus          = clouds.Cirrus;
        data.CloudBands      = clouds.Bands;
        bool everywhere = clouds.CirrusNorth <= clouds.CirrusSouth;
        data.CirrusSouth =
            everywhere ? -2 : MathF.Sin(float.DegreesToRadians(
                clouds.CirrusSouth));
        data.CirrusNorth =
            everywhere ? 2 : MathF.Sin(float.DegreesToRadians(
                clouds.CirrusNorth));
    }

    static void Add(ref BodyData data, Atmosphere air)
    {
        // W plikach są milionowe części 1/m, shader liczy w 1/m.
        const float micro = 1e-6f;
        data.AtmosphereTop = (float)air.Height;
        data.ScaleHeight   = (float)air.ScaleHeight;
        data.Scatter       = new Vector3(air.Scatter) * micro;
        data.Haze          = air.Haze * micro;
        data.Ozone         = air.Ozone;
        if (air.Mist is { } mist)
            (data.MistAt, data.MistDepth) = (mist.Altitude, mist.Depth);
    }
}
