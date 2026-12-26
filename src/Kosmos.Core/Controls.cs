using System.Numerics;
using Kosmos.Interface;

namespace Kosmos;

/// <summary>Jednorazowe polecenia gracza.</summary>
public enum Command
{
    /// <summary>Pełny ciąg.</summary>
    FullThrottle,

    /// <summary>Wyłączenie silnika.</summary>
    CutThrottle,

    /// <summary>Szybszy czas.</summary>
    WarpUp,

    /// <summary>Wolniejszy czas.</summary>
    WarpDown,

    /// <summary>Włącza lub wyłącza trzymanie w stronę ruchu.</summary>
    Prograde,

    /// <summary>Włącza lub wyłącza trzymanie przeciw ruchowi.</summary>
    Retrograde,

    /// <summary>Włącza lub wyłącza trzymanie w pionie.</summary>
    Vertical,

    /// <summary>Odrzuca pracujący człon.</summary>
    Stage,

    /// <summary>Otwiera wszystkie spadochrony.</summary>
    Chutes,

    /// <summary>Lot od nowa.</summary>
    Restart,

    /// <summary>Następna rakieta.</summary>
    NextRocket,

    /// <summary>Następne miejsce startu.</summary>
    NextBody,

    /// <summary>Zapis w pamięci.</summary>
    QuickSave,

    /// <summary>Powrót do zapisu.</summary>
    QuickLoad,

    /// <summary>Mapa układu albo widok z bliska.</summary>
    Map,

    /// <summary>Na mapie: następne ciało na środku.</summary>
    NextFocus,

    /// <summary>Pauza, a w pauzie powrót do lotu.</summary>
    Pause,

    /// <summary>W menu: start.</summary>
    Confirm,
}

/// <summary>Mysz albo palec w jednej klatce.</summary>
/// <param name="X">Piksele od lewej krawędzi okna.</param>
/// <param name="Y">Piksele od górnej krawędzi okna.</param>
/// <param name="Pressed">Czy właśnie wciśnięto przycisk.</param>
/// <param name="Released">Czy właśnie go puszczono.</param>
/// <param name="Asked">
/// Czy właśnie kliknięto prawym przyciskiem albo przytrzymano palec, żeby
/// zapytać o to, co jest pod wskaźnikiem.
/// </param>
public readonly record struct Pointer(
    float X, float Y, bool Pressed, bool Released, bool Asked = false);

/// <summary>
/// Stan sterowania w jednej klatce. Wypełnia go platforma: klawiatura i mysz
/// albo dotyk.
/// </summary>
public readonly record struct Controls
{
    /// <summary>
    /// Ster od -1 do 1 na osiach rakiety: X pochylenie, Y obrót,
    /// Z odchylenie.
    /// </summary>
    public Vector3 Steer { get; init; }

    /// <summary>Zmiana ciągu, od -1 do 1.</summary>
    public float Throttle { get; init; }

    /// <summary>Ciąg ustawiony wprost, 0..1; brak = bez zmian.</summary>
    public float? ThrottleAt { get; init; }

    /// <summary>Przeciągnięcie kamery w prawo, piksele.</summary>
    public float DragX { get; init; }

    /// <summary>Przeciągnięcie kamery w dół, piksele.</summary>
    public float DragY { get; init; }

    /// <summary>Przybliżenie, ząbki kółka myszy.</summary>
    public float Zoom { get; init; }

    /// <summary>
    /// Wpisane znaki, dla pól tekstowych.
    /// </summary>
    public string? Typed { get; init; }

    /// <summary>Wciśnięte klawisze edycji, też dla pól tekstowych.</summary>
    public EditKeys Editing { get; init; }

    /// <summary>Wskaźnik, którym klika się interfejs.</summary>
    public Pointer Pointer { get; init; }
}
