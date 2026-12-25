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
public readonly record struct CraftInput(
    Vector3 Steer, double Throttle, Attitude Hold = Attitude.Free)
{
    // To samo sterowanie z wartościami w dozwolonych zakresach.
    internal CraftInput Sanitized() => new(
        new(Axis(Steer.X), Axis(Steer.Y), Axis(Steer.Z)),
        double.IsFinite(Throttle) ? Math.Clamp(Throttle, 0, 1) : 0,
        Enum.IsDefined(Hold) ? Hold : Attitude.Free);

    internal void Write(BinaryWriter writer)
    {
        writer.Write(Steer);
        writer.Write(Throttle);
        writer.Write((byte)Hold);
    }

    internal static CraftInput Read(BinaryReader reader) =>
        new CraftInput(
            reader.ReadVector3(),
            reader.ReadFinite(),
            (Attitude)reader.ReadByte()).Sanitized();

    static float Axis(float value) =>
        float.IsFinite(value) ? Math.Clamp(value, -1, 1) : 0;
}
