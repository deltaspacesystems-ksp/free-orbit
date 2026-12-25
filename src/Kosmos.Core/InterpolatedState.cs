using System.Numerics;

namespace Kosmos;

/// <summary>
/// Stan do narysowania, pośredni między dwoma taktami. Ekran odświeża się
/// w innym rytmie niż świat, więc bez tego ruch by szarpał.
/// </summary>
sealed class InterpolatedState
{
    World world;
    int[] crafts = [];          // numery statków, dla których są tablice
    NBody before, drawn;
    Quaternion[] rotationsBefore = [], rotations = [];

    public InterpolatedState(World world)
    {
        this.world = world;
        Resize();
    }

    /// <summary>Czas świata, z którego jest ten obraz, s.</summary>
    public double Time { get; private set; }

    /// <summary>Położenia ciał i statków w świecie, m.</summary>
    public ReadOnlySpan<Vector3D> Positions => drawn.Positions;

    /// <summary>Obrót statku.</summary>
    public Quaternion RotationOf(Craft craft) => rotations[craft.Index];

    /// <summary>
    /// Przechodzi na świat po takcie. Gdy zmienił się skład statków, nie ma
    /// z czego liczyć stanu pośredniego, więc zaczyna od nowa.
    /// </summary>
    public void Follow(World followed)
    {
        world = followed;
        bool same = crafts.Length == world.Crafts.Count;
        for (int i = 0; same && i < crafts.Length; i++)
            same = crafts[i] == world.Crafts[i].Id;
        if (!same) Resize();
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(
        nameof(before), nameof(drawn))]
    void Resize()
    {
        crafts = [.. world.Crafts.Select(craft => craft.Id)];
        before = new(world.System.State.Mu, crafts.Length);
        drawn = new(world.System.State.Mu, crafts.Length);
        rotationsBefore = new Quaternion[crafts.Length];
        rotations = new Quaternion[crafts.Length];
        RememberTick();
        Blend(1);
    }

    /// <summary>Zapamiętuje stan; wołać tuż przed taktem świata.</summary>
    public void RememberTick()
    {
        before.CopyFrom(world.System.State);
        for (int i = 0; i < crafts.Length; i++)
            rotationsBefore[i] = world.Crafts[i].Rotation;
    }

    /// <summary>
    /// Ustala stan pośredni: 0 to poprzedni takt, 1 to ostatni.
    /// </summary>
    public void Blend(float part)
    {
        NBody latest = world.System.State;
        for (int i = 0; i < drawn.Positions.Length; i++)
        {
            Vector3D from = before.Positions[i];
            drawn.Positions[i] = from + (latest.Positions[i] - from) * part;
        }
        Time = double.Lerp(before.Time, latest.Time, part);
        for (int i = 0; i < crafts.Length; i++)
            rotations[i] = Quaternion.Slerp(
                rotationsBefore[i], world.Crafts[i].Rotation, part);
    }
}
