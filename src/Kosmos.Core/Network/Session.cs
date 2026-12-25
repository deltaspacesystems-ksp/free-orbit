namespace Kosmos.Network;

/// <summary>Jeden gracz na liście.</summary>
/// <param name="CraftId">Numer jego statku.</param>
/// <param name="Name">Imię.</param>
/// <param name="Warp">
/// Jakie chce przyspieszenie czasu. Obowiązuje najmniejsze z życzeń.
/// </param>
readonly record struct Player(int CraftId, string Name, int Warp);

/// <summary>
/// Rozgrywka widziana przez jednego gracza. Gra nie zmienia świata sama,
/// tylko prosi o to tutaj, więc nie musi wiedzieć, czy jest gospodarzem,
/// gościem, czy gra sama.
/// </summary>
abstract class Session : IDisposable
{
    /// <summary>
    /// Świat. Po <see cref="Step"/> może to być inny obiekt.
    /// </summary>
    public World World { get; protected set; } = null!;

    /// <summary>Numer statku tego gracza.</summary>
    public int ShipId { get; protected set; }

    /// <summary>Pogoda na początku rozgrywki.</summary>
    public Forecast Forecast { get; protected set; }

    /// <summary>Czas świata, w którym była ta pogoda, s.</summary>
    public double WeatherSince { get; protected set; }

    /// <summary>Gracze, razem z tym.</summary>
    public IReadOnlyList<Player> Players { get; protected set; } = [];

    /// <summary>Czy to gra w sieci, której nie wolno zatrzymać.</summary>
    public abstract bool Shared { get; }

    /// <summary>Dlaczego rozgrywka się skończyła; null = trwa.</summary>
    public string? Ended { get; protected set; }

    /// <summary>
    /// Ile razy szybciej niż zegar odtwarzać takty. Gość goni gospodarza
    /// albo na niego czeka.
    /// </summary>
    public virtual double Pace => 1;

    /// <summary>Przyspieszenie czasu, o które prosi ten gracz.</summary>
    public abstract int Wish { get; set; }

    /// <summary>Ustawia sterowanie statku; wołać w każdej klatce.</summary>
    public abstract void Steer(in CraftInput input);

    /// <summary>Prosi o nową rakietę na platformie.</summary>
    public abstract void Restart();

    /// <summary>Odbiera i wysyła wiadomości; wołać w każdej klatce.</summary>
    public virtual void Poll() { }

    /// <summary>Przesuwa świat o jeden takt.</summary>
    /// <returns>False, gdy na ten takt trzeba jeszcze poczekać.</returns>
    public abstract bool Step();

    public virtual void Dispose() { }
}
