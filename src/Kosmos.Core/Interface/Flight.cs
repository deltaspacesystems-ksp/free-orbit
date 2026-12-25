using System.Numerics;
using Kosmos.Network;

namespace Kosmos.Interface;

/// <summary>Wszystko, co ekran lotu musi wiedzieć o jednej klatce.</summary>
/// <param name="World">Świat.</param>
/// <param name="Craft">Statek gracza.</param>
/// <param name="Path">Policzony już tor statku.</param>
/// <param name="Rotation">Obrót, w którym statek jest rysowany.</param>
/// <param name="MissionTime">
/// Sekundy od startu; brak = jeszcze nie wystartował.
/// </param>
/// <param name="MapOpen">Czy widać mapę.</param>
/// <param name="Players">Gracze; w grze solo jeden.</param>
readonly record struct Flight(
    World World,
    Craft Craft,
    Trajectory Path,
    Quaternion Rotation,
    double? MissionTime,
    bool MapOpen,
    IReadOnlyList<Player> Players);
