using Kosmos.Rendering;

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

    /// <summary>To, co robi gracz; wypełnia je okno.</summary>
    PlayerInput Input { get; }

    /// <summary>Uruchamia Vulkana rysującego w tym oknie.</summary>
    Renderer CreateRenderer();

    /// <summary>Przerabia zaległe zdarzenia systemu.</summary>
    /// <returns>False, gdy gracz zamknął okno.</returns>
    bool ProcessEvents();
}
