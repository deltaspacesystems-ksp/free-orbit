using System.Numerics;

namespace Kosmos;

/// <summary>Kierunek, w którym autopilot trzyma nos statku.</summary>
public enum Attitude : byte
{
    /// <summary>Autopilot wyłączony, liczy się ster gracza.</summary>
    Free,

    /// <summary>W stronę ruchu.</summary>
    Prograde,

    /// <summary>Przeciwnie do ruchu.</summary>
    Retrograde,

    /// <summary>Od środka ciała odniesienia.</summary>
    Vertical,
}

/// <summary>
/// Wszystko, czym gracz, skrypt albo klient sieciowy wpływa na statek. Trafia
/// do świata tylko przez <see cref="World.Apply"/>.
/// </summary>
/// <param name="Steer">
/// Ster od -1 do 1 na osiach statku: X pochylenie, Y obrót, Z odchylenie.
/// </param>
/// <param name="Throttle">Ciąg od 0 do 1.</param>
/// <param name="Hold">Co trzyma autopilot.</param>
/// <param name="Stage">Ile członów ma być już odrzuconych.</param>
/// <param name="Switches">
/// Przełączone części, po bicie na numer części w rakiecie.
/// </param>
public readonly record struct CraftInput(
    Vector3 Steer, double Throttle, Attitude Hold = Attitude.Free,
    byte Stage = 0, UInt128 Switches = default)
{
    /// <summary>Czy ta część jest przełączona.</summary>
    /// <param name="part">Numer części.</param>
    public bool Switched(int part) => (Switches >> part & 1) != 0;

    /// <summary>To samo sterowanie z jedną częścią przełączoną.</summary>
    /// <param name="part">Numer części.</param>
    public CraftInput Toggle(int part) =>
        this with { Switches = Switches ^ UInt128.One << part };

    // To samo sterowanie z wartościami w dozwolonych zakresach.
    internal CraftInput Sanitized() => new(
        new(Axis(Steer.X), Axis(Steer.Y), Axis(Steer.Z)),
        double.IsFinite(Throttle) ? Math.Clamp(Throttle, 0, 1) : 0,
        Enum.IsDefined(Hold) ? Hold : Attitude.Free, Stage, Switches);

    internal void Write(BinaryWriter writer)
    {
        writer.Write(Steer);
        writer.Write(Throttle);
        writer.Write((byte)Hold);
        writer.Write(Stage);
        writer.Write((ulong)(Switches >> 64));
        writer.Write((ulong)Switches);
    }

    internal static CraftInput Read(BinaryReader reader) =>
        new CraftInput(
            reader.ReadVector3(),
            reader.ReadFinite(),
            (Attitude)reader.ReadByte(),
            reader.ReadByte(),
            new(reader.ReadUInt64(), reader.ReadUInt64())).Sanitized();

    static float Axis(float value) =>
        float.IsFinite(value) ? Math.Clamp(value, -1, 1) : 0;
}
