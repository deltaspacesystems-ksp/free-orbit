using FreeOrbit;

namespace Kosmos.BadMod;

/// <summary>Nigdy się nie uruchomi, bo File nie istnieje dla modów.</summary>
public sealed class Deleting : Mod
{
    public override void Tick() => File.Delete("zapis");
}
