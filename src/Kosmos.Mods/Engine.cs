using System.Runtime.CompilerServices;

namespace FreeOrbit;

/// <summary>
/// Wejście do gry. Treści tych metod nie ma, bo podstawia ją Natives.Game.cs
/// w Kosmos.Core; parametry muszą się zgadzać z tamtą tabelą.
/// </summary>
static class Engine
{
    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern double World(WorldNumber which);
    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern void Notify(string text);

    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern int ShipCount();
    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern int ShipAt(int index);
    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern bool ShipExists(int id);
    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern string Rocket(int id);
    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern double Ship(int id, ShipNumber which);
    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern double ShipAxis(int id, ShipVector which, int axis);

    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern void SetShip(int id, ShipNumber which, double value);
    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern void SetSteer(int id, double x, double y, double z);
    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern void Push(int id, double x, double y, double z);
    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern void Show(int id, string label, string value);

    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern int BodyCount();
    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern string BodyName(int index);
    [MethodImpl(MethodImplOptions.InternalCall)]
    public static extern double Body(int index, BodyNumber which);
}
