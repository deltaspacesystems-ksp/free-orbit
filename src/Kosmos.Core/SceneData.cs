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
    public float PlumeRadius;
    public float PlumeCell;
    public float PlumeCore;
    public float PlumeSpread;
    public float PlumeShock;
    public float PlumeBurning;
    public float PlumeHeight;
    public float Skin;
    public float Plasma;
    public Vector3 AirFlow;
    public float ThinAir;
    public BodyArray Bodies;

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
    }

    [InlineArray(Content.MaxBodies)]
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
    /// <param name="Plume">Strumień gazów z silnika.</param>
    /// <param name="Reentry">Rozżarzone powietrze.</param>
    /// <param name="Forecast">
    /// Pogoda wokół platformy startowej, z ChangingWeather.
    /// </param>
    /// <param name="SmokeCount">Liczba węzłów smugi dymu.</param>
    /// <param name="SmokeAnchor">
    /// Kamera względem początku smugi, m.
    /// </param>
    public readonly record struct Effects(
        float CrashAge,
        float Clock,
        float PixelAngle,
        int CloudSteps,
        (Vector3D Right, Vector3D Up) Past,
        Vector3 Moved,
        Plume Plume,
        Reentry Reentry,
        float Forecast,
        int SmokeCount,
        Vector3 SmokeAnchor);

    /// <summary>Opisuje świat widziany z podanej kamery.</summary>
    public static SceneData Describe(
        World world,
        Craft craft,
        InterpolatedState state,
        in View view,
        in Effects effects)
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
            Flame      = craft.Burning ? (float)craft.Input.Throttle : 0,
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
            BodyCount  = bodies.Length,
        };
        Add(ref scene, effects);

        Span<int> order = stackalloc int[bodies.Length];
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
                Map = MapNumber(bodies, order[slot]),
                Forecast = bodies[order[slot]].LaunchSites.Length > 0
                    ? effects.Forecast
                    : 0,
            };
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
        scene.PlumeExit    = effects.Plume.Exit;
        scene.PlumeRadius  = effects.Plume.Radius;
        scene.PlumeCell    = effects.Plume.Cell;
        scene.PlumeCore    = effects.Plume.Core;
        scene.PlumeSpread  = effects.Plume.Spread;
        scene.PlumeShock   = effects.Plume.Shock;
        scene.PlumeBurning = effects.Plume.Burning;
        scene.Skin         = effects.Reentry.Skin;
        scene.Plasma       = effects.Reentry.Plasma;
        scene.AirFlow      = effects.Reentry.AirFlow;
        scene.ThinAir      = effects.Reentry.ThinAir;
    }

    // Karta dostaje mapy w kolejności ciał, które je mają.
    static int MapNumber(Body[] bodies, int body)
    {
        if (bodies[body].Surface == null) return -1;
        int number = 0;
        for (int i = 0; i < body; i++)
            if (bodies[i].Surface != null) number++;
        return number;
    }

    // Shader rysuje ciała po kolei, więc bliższe muszą zakryć dalsze.
    static void SortFarthestFirst(
        Span<int> order, ReadOnlySpan<Vector3D> positions, Vector3D camera)
    {
        Span<double> nearness = stackalloc double[order.Length];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
            nearness[i] = -(positions[i] - camera).Length;
        }
        nearness.Sort(order);
    }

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
                { LaunchSites.Length: > 0 } => BodyKind.WithLaunchPad,
                _ => BodyKind.Plain,
            },
            ToStar      = toStar.ToSingle(),
            Meridian    = axes.Meridian.ToSingle(),
            Pole        = (-axes.South).ToSingle(),
            Anchor      = Wrapped(axes.ToLocal(camera)).ToSingle(),
            Pad         = NearestPad(body, axes, camera).ToSingle(),
        };
        if (body.Surface is { } surface) Add(ref data, surface);
        if (body.Look is { } look) Add(ref data, look);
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

    static Vector3D Wrapped(Vector3D v) => new(
        v.X % DetailPeriod, v.Y % DetailPeriod, v.Z % DetailPeriod);

    // Platforma najbliższa kamery, względem niej.
    static Vector3D NearestPad(
        Body body, in BodyAxes axes, Vector3D camera)
    {
        Vector3D nearest = -camera;
        double shortest = double.MaxValue;
        foreach (LaunchSite site in body.LaunchSites)
        {
            Vector3D spot = site.Direction;
            double height = body.Radius + body.GroundAt(spot);
            Vector3D pad = axes.ToWorld(spot) * height - camera;
            if (pad.Length >= shortest) continue;
            (nearest, shortest) = (pad, pad.Length);
        }
        return nearest;
    }

    static void Add(ref BodyData data, Surface surface)
    {
        data.HasLights = surface.Lights == null ? 0 : 1;
        if (surface.Height is not { } height) return;
        data.HighestGround = (float)height.Highest;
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

    static void Add(ref BodyData data, Clouds clouds)
    {
        data.CloudBottom     = clouds.Bottom;
        data.CloudTop        = clouds.Top;
        data.CloudCoverage   = clouds.Coverage;
        data.CloudExtinction = clouds.Extinction;
        data.Cirrus          = clouds.Cirrus;
        data.CloudBands      = clouds.Bands;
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
    }
}
