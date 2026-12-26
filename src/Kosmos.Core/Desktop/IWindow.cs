using Kosmos.Interface;
using Kosmos.Rendering;
using Kosmos.Sound;

namespace Kosmos.Desktop;

/// <summary>
/// Okno jednego systemu operacyjnego. To jedyne, co trzeba napisać, żeby gra
/// działała na nowym systemie komputerowym.
/// </summary>
public interface IWindow : IDisposable
{
    /// <summary>Szerokość wnętrza, piksele; 0 = zwinięte.</summary>
    int Width { get; }

    /// <summary>Wysokość wnętrza, piksele; 0 = zwinięte.</summary>
    int Height { get; }

    /// <summary>
    /// Pas po lewej i po prawej, który zasłania obudowa, piksele.
    /// </summary>
    int SideInset => 0;

    /// <summary>
    /// Gdzie jest wyspa z kamerą: -1 po lewej, 1 po prawej, 0 = nie ma.
    /// </summary>
    int IslandSide => 0;

    /// <summary>Czy gra teraz muzyka z innego programu.</summary>
    bool OthersPlay => false;

    /// <summary>To, co robi gracz; wypełnia je okno.</summary>
    PlayerInput Input { get; }

    /// <summary>Przyrządy do dotyku; null = gra się klawiaturą.</summary>
    TouchPad? Touch => null;

    /// <summary>Uruchamia Vulkana rysującego w tym oknie.</summary>
    Renderer CreateRenderer();

    /// <summary>
    /// Otwiera głośnik; null albo <see cref="IOException"/>, gdy go nie ma.
    /// Wołane z wątku, który potem gra.
    /// </summary>
    ISpeaker? OpenSpeaker();

    /// <summary>Przerabia zaległe zdarzenia systemu.</summary>
    /// <returns>False, gdy gracz zamknął okno.</returns>
    bool ProcessEvents();
}
