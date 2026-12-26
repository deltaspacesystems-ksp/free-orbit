using System.Numerics;
using System.Runtime.InteropServices;

#pragma warning disable CS0169 // puste pola trzymają układ GLSL

namespace Kosmos;

/// <summary>
/// Rakiety innych graczy opisane dla karty, jak blok Fleet
/// w rocketspace.glsl.
/// </summary>
// shortcut: rysuje najwyżej siedem najbliższych rakiet i bez smug dymu;
// zwiększyć Most i MAX_SHIPS, gdy gracze będą latać w większych grupach.
sealed class Fleet
{
    /// <summary>Najwięcej cudzych rakiet naraz, jak MAX_SHIPS.</summary>
    public const int Most = 7;

    // Dalej rakieta jest mniejsza niż piksel, jak ROCKET_VISIBLE.
    const double Visible = 5000;        // m

    // Jedna rakieta, jak struktura Ship w rocketspace.glsl.
    struct ShipData
    {
        public Vector3 Rocket;
        public float Flame;
        public Quaternion Rotation;
        public Vector3 Paint;
        public float HullRadius;
        public Vector3 Accent;
        public float FinSpan;
        public float TankLength;
        public float NoseLength;
        public float WingSpan;
        public float WingChord;
        public float CrashAge;
        public float Skin;
        public float PlumeExit;
        public float FireRed;
        public float FireGreen;
        public float PlumeLength;
        public float FireBlue;
        public float FirstFlow;
        public float FlowCount;
        public float PlumeHeight;
        float unused0, unused1;
    }

    const int FlowsStart = 1 + Most * 8;

    // Liczba rakiet, rakiety po osiem wektorów i silniki z Flames.cs,
    // zaczynając od własnych.
    readonly Vector4[] packed =
        new Vector4[FlowsStart + Flames.Most * Flames.Size];

    /// <summary>Ile silników własnej rakiety opisano ostatnio.</summary>
    public int OwnFlows { get; private set; }

    // Sekundy od rozbicia według numeru statku.
    readonly Dictionary<int, float> wrecks = [];

    /// <summary>Zapomina wraki; wołać przy nowej rozgrywce.</summary>
    public void Clear() => wrecks.Clear();

    /// <summary>Liczy, jak dawno rozbiły się wraki.</summary>
    public void Update(World world, float seconds)
    {
        foreach (Craft craft in world.Crafts)
            if (craft.Crashed)
                wrecks[craft.Id] =
                    wrecks.GetValueOrDefault(craft.Id) + seconds;
    }

    /// <summary>Opisuje rakiety od najdalszej do najbliższej.</summary>
    /// <param name="world">Świat.</param>
    /// <param name="own">Statek gracza; ten opisuje SceneData.</param>
    /// <param name="state">Stan do narysowania.</param>
    /// <param name="view">Widok kamery.</param>
    public ReadOnlySpan<Vector4> Describe(
        World world, Craft own, InterpolatedState state, in View view)
    {
        packed[0] = default;
        int flows = OwnFlows = Flames.Describe(
            own, packed.AsSpan(FlowsStart));
        if (world.Crafts.Count < 2) return packed;

        Vector3D camera = view.Position;
        double DistanceTo(Craft craft) =>
            (InterpolatedPosition(state, craft) - camera).Length;
        Craft[] shown =
        [
            .. world.Crafts
                .Where(craft => craft != own && DistanceTo(craft) < Visible)
                .OrderBy(DistanceTo)
                .Take(Most)
                .Reverse(),
        ];
        double ownDistance = view.FromRocket.Length;
        int farther = shown.Count(craft => DistanceTo(craft) > ownDistance);
        packed[0] = new(shown.Length, farther, 0, 0);
        Span<ShipData> ships =
            MemoryMarshal.Cast<Vector4, ShipData>(packed.AsSpan(1));
        for (int i = 0; i < shown.Length; i++)
            {
            ships[i] = Describe(shown[i], state, camera);
            int added = Flames.Describe(
                shown[i], packed.AsSpan(FlowsStart + flows * Flames.Size));
            (ships[i].FirstFlow, ships[i].FlowCount) = (flows, added);
            flows += added;
        }
        return packed;
    }

    static Vector3D InterpolatedPosition(
        InterpolatedState state, Craft craft) => state.Positions[craft.Slot];

    ShipData Describe(Craft craft, InterpolatedState state, Vector3D camera)
    {
        RocketLook look = craft.Rocket.Look;
        Flames.Fire fire = Flames.Sum(craft);
        return new()
        {
            Rocket       = (camera - state.Positions[craft.Slot]).ToSingle(),
            Flame        = craft.Burning ? (float)craft.Input.Throttle : 0,
            Rotation     = state.RotationOf(craft),
            Paint        = look.Body.Linear,
            HullRadius   = look.Radius,
            Accent       = look.Accent.Linear,
            FinSpan      = look.FinSpan,
            TankLength   = look.TankLength,
            NoseLength   = look.NoseLength,
            WingSpan     = look.WingSpan,
            WingChord    = look.WingChord,
            CrashAge     = craft.Crashed
                ? wrecks.GetValueOrDefault(craft.Id)
                : -1,
            // Żar i plazmę przy wejściu w atmosferę widać tylko u siebie.
            Skin         = (float)Heating.Ambient,
            PlumeExit    = fire.Exit,
            PlumeLength  = fire.Length,
            FireRed      = fire.Color.X,
            FireGreen    = fire.Color.Y,
            FireBlue     = fire.Color.Z,
            PlumeHeight  = (float)craft.Height,
        };
    }
}
