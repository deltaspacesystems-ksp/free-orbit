namespace FreeOrbit;

/// <summary>
/// Mod w C#. Gra tworzy po jednym obiekcie każdej klasy, która z niej
/// dziedziczy. Pola moda trafiają do zapisu gry i do graczy w sieci same.
/// </summary>
/// <example>
/// <code>
/// public sealed class FuelGauge : Mod
/// {
///     public override void Tick()
///     {
///         foreach (Ship ship in Game.Ships)
///             ship.Show("Paliwo", $"{ship.Fuel:F0} kg");
///     }
/// }
/// </code>
/// </example>
public abstract class Mod
{
    /// <summary>Raz, przed pierwszym taktem świata.</summary>
    public virtual void Start() { }

    /// <summary>
    /// W każdym takcie, 50 razy na sekundę, tuż przed fizyką.
    /// </summary>
    public virtual void Tick() { }
}

/// <summary>Cały świat gry.</summary>
public static class Game
{
    /// <summary>Czas świata, s.</summary>
    public static double Time => Engine.World(WorldNumber.Time);

    /// <summary>Ile sekund świata trwa ten takt.</summary>
    public static double Step => Engine.World(WorldNumber.Step);

    /// <summary>Przyspieszenie czasu.</summary>
    public static int Warp => (int)Engine.World(WorldNumber.Warp);

    /// <summary>Liczba taktów od początku.</summary>
    public static long Ticks => (long)Engine.World(WorldNumber.Ticks);

    /// <summary>Wszystkie statki.</summary>
    public static Ship[] Ships
    {
        get
        {
            var ships = new Ship[Engine.ShipCount()];
            for (int i = 0; i < ships.Length; i++)
                ships[i] = new(Engine.ShipAt(i));
            return ships;
        }
    }

    /// <summary>Gwiazda, planety i księżyce.</summary>
    public static Body[] Bodies
    {
        get
        {
            var bodies = new Body[Engine.BodyCount()];
            for (int i = 0; i < bodies.Length; i++) bodies[i] = new(i);
            return bodies;
        }
    }

    /// <summary>Statek o podanym numerze albo null.</summary>
    public static Ship? FindShip(int id) =>
        Engine.ShipExists(id) ? new(id) : null;

    /// <summary>Pokazuje wszystkim graczom krótki komunikat.</summary>
    public static void Notify(string text) => Engine.Notify(text);
}

/// <summary>Kierunek, w którym autopilot trzyma nos statku.</summary>
public enum Hold
{
    /// <summary>Autopilot wyłączony.</summary>
    Free,

    /// <summary>W stronę ruchu.</summary>
    Prograde,

    /// <summary>Przeciwnie do ruchu.</summary>
    Retrograde,

    /// <summary>Od środka ciała.</summary>
    Vertical,
}

/// <summary>
/// Statek. Położenia i prędkości są względem <see cref="Body"/>. Gdy statek
/// zniknął, wszystko poza <see cref="Exists"/> i <see cref="Id"/> rzuca
/// wyjątek.
/// </summary>
public sealed class Ship : IEquatable<Ship>
{
    internal Ship(int id) => Id = id;

    /// <summary>Stały numer statku.</summary>
    public int Id { get; }

    /// <summary>Czy statek jeszcze jest.</summary>
    public bool Exists => Engine.ShipExists(Id);

    /// <summary>Nazwa pliku rakiety bez ".json".</summary>
    public string Rocket => Engine.Rocket(Id);

    /// <summary>Paliwo, kg; zapis przycina do pojemności.</summary>
    public double Fuel
    {
        get => Number(ShipNumber.Fuel);
        set => Engine.SetShip(Id, ShipNumber.Fuel, value);
    }

    /// <summary>Pojemność zbiorników, kg.</summary>
    public double MaxFuel => Number(ShipNumber.MaxFuel);

    /// <summary>Energia w akumulatorach, J.</summary>
    public double Charge => Number(ShipNumber.Charge);

    /// <summary>Pojemność akumulatorów, J; 0 = nie ma ich.</summary>
    public double MaxCharge => Number(ShipNumber.MaxCharge);

    /// <summary>Napięcie instalacji, V.</summary>
    public double Volts => Number(ShipNumber.Volts);

    /// <summary>Prąd z akumulatorów, A; ujemny = ładowanie.</summary>
    public double Amps => Number(ShipNumber.Amps);

    /// <summary>Moc źródeł, W.</summary>
    public double PowerMade => Number(ShipNumber.PowerMade);

    /// <summary>Moc odbiorników, W.</summary>
    public double PowerUsed => Number(ShipNumber.PowerUsed);

    /// <summary>Czy jest prąd; bez niego nie ma sterów ani silnika.
    /// </summary>
    public bool Powered => Number(ShipNumber.Powered) != 0;

    /// <summary>
    /// Ciąg, 0 do 1. Gracz też nim steruje, więc żeby go przytrzymać, trzeba
    /// ustawiać go w każdym takcie. Tak samo <see cref="Steer"/>
    /// i <see cref="Hold"/>.
    /// </summary>
    public double Throttle
    {
        get => Number(ShipNumber.Throttle);
        set => Engine.SetShip(Id, ShipNumber.Throttle, value);
    }

    /// <summary>Co trzyma autopilot.</summary>
    public Hold Hold
    {
        get => (Hold)(int)Number(ShipNumber.Hold);
        set => Engine.SetShip(Id, ShipNumber.Hold, (int)value);
    }

    /// <summary>
    /// Ster, -1 do 1 na osiach statku: X pochylenie, Y obrót, Z odchylenie.
    /// </summary>
    public Vector Steer
    {
        get => Read(ShipVector.Steer);
        set => Engine.SetSteer(Id, value.X, value.Y, value.Z);
    }

    /// <summary>Masa z paliwem, kg.</summary>
    public double Mass => Number(ShipNumber.Mass);

    /// <summary>Wysokość nad poziomem morza, m.</summary>
    public double Altitude => Number(ShipNumber.Altitude);

    /// <summary>Wysokość nad gruntem, m.</summary>
    public double Height => Number(ShipNumber.Height);

    /// <summary>Najwyższy punkt orbity nad poziomem morza, m.</summary>
    public double Apoapsis => Number(ShipNumber.Apoapsis);

    /// <summary>Najniższy punkt orbity nad poziomem morza, m.</summary>
    public double Periapsis => Number(ShipNumber.Periapsis);

    /// <summary>Temperatura poszycia, K.</summary>
    public double SkinTemperature => Number(ShipNumber.SkinTemperature);

    /// <summary>Temperatura, przy której statek się rozpada, K.</summary>
    public double HeatLimit => Number(ShipNumber.HeatLimit);

    /// <summary>Przeciążenie, g.</summary>
    public double Load => Number(ShipNumber.Load);

    /// <summary>Prędkość w stosunku do prędkości dźwięku.</summary>
    public double Mach => Number(ShipNumber.Mach);

    /// <summary>Gęstość powietrza, kg/m³.</summary>
    public double AirDensity => Number(ShipNumber.AirDensity);

    /// <summary>Napór powietrza, Pa.</summary>
    public double DynamicPressure => Number(ShipNumber.DynamicPressure);

    /// <summary>O ile silnik może zmienić prędkość, m/s.</summary>
    public double DeltaV => Number(ShipNumber.DeltaV);

    /// <summary>Czy stoi na gruncie.</summary>
    public bool Landed => Number(ShipNumber.Landed) != 0;

    /// <summary>Czy jest zniszczony.</summary>
    public bool Crashed => Number(ShipNumber.Crashed) != 0;

    /// <summary>Czy silnik pracuje.</summary>
    public bool Burning => Number(ShipNumber.Burning) != 0;

    /// <summary>Czy bez ciągu będzie krążyć.</summary>
    public bool InOrbit => Number(ShipNumber.InOrbit) != 0;

    /// <summary>Ciało, przy którym leci.</summary>
    public Body Body => new((int)Number(ShipNumber.Body));

    /// <summary>Położenie względem środka ciała, m.</summary>
    public Vector Position => Read(ShipVector.Position);

    /// <summary>Prędkość względem środka ciała, m/s.</summary>
    public Vector Velocity => Read(ShipVector.Velocity);

    /// <summary>Prędkość względem gruntu, m/s.</summary>
    public Vector SurfaceVelocity => Read(ShipVector.SurfaceVelocity);

    /// <summary>Prędkość względem powietrza, m/s.</summary>
    public Vector AirVelocity => Read(ShipVector.AirVelocity);

    /// <summary>Kierunek nosa, długość 1.</summary>
    public Vector Nose => Read(ShipVector.Nose);

    /// <summary>Kierunek od środka ciała, długość 1.</summary>
    public Vector Up => Position.Unit;

    /// <summary>
    /// Dodatkowa siła na ten takt, N, w osiach świata. Kolejne wywołania się
    /// sumują.
    /// </summary>
    public void Push(Vector force) =>
        Engine.Push(Id, force.X, force.Y, force.Z);

    /// <summary>
    /// Wiersz na ekranie gracza, który leci tym statkiem. Znika, gdy mod nie
    /// pokaże go w następnym takcie.
    /// </summary>
    public void Show(string label, string value) =>
        Engine.Show(Id, label, value);

    /// <inheritdoc/>
    public bool Equals(Ship? other) => other is not null && other.Id == Id;

    /// <inheritdoc/>
    public override bool Equals(object? other) => Equals(other as Ship);

    /// <inheritdoc/>
    public override int GetHashCode() => Id;

    public static bool operator ==(Ship? a, Ship? b) =>
        a is null ? b is null : a.Equals(b);

    public static bool operator !=(Ship? a, Ship? b) => !(a == b);

    double Number(ShipNumber which) => Engine.Ship(Id, which);

    Vector Read(ShipVector which) => new(
        Engine.ShipAxis(Id, which, 0),
        Engine.ShipAxis(Id, which, 1),
        Engine.ShipAxis(Id, which, 2));
}

/// <summary>Gwiazda, planeta albo księżyc.</summary>
public sealed class Body
{
    internal Body(int index) => Index = index;

    /// <summary>Numer w <see cref="Game.Bodies"/>.</summary>
    public int Index { get; }

    /// <summary>Nazwa na ekranie.</summary>
    public string Name => Engine.BodyName(Index);

    /// <summary>Promień, m.</summary>
    public double Radius => Engine.Body(Index, BodyNumber.Radius);

    /// <summary>Przyspieszenie grawitacyjne przy gruncie, m/s².</summary>
    public double SurfaceGravity =>
        Engine.Body(Index, BodyNumber.SurfaceGravity);

    /// <summary>Gdzie kończy się powietrze, m; 0 = próżnia.</summary>
    public double AtmosphereTop =>
        Engine.Body(Index, BodyNumber.AtmosphereTop);

    /// <summary>Położenie w świecie, m.</summary>
    public Vector Position => new(
        Engine.Body(Index, BodyNumber.PositionX),
        Engine.Body(Index, BodyNumber.PositionY),
        Engine.Body(Index, BodyNumber.PositionZ));
}

/// <summary>Trzy liczby: położenie, prędkość, siła albo kierunek.</summary>
public readonly struct Vector(double x, double y, double z)
{
    public double X { get; } = x;
    public double Y { get; } = y;
    public double Z { get; } = z;

    /// <summary>Długość.</summary>
    public double Length => Math.Sqrt(Dot(this, this));

    /// <summary>Ten sam kierunek o długości 1; zero zostaje zerem.</summary>
    public Vector Unit
    {
        get
        {
            double length = Length;
            return length > 0 ? this / length : default;
        }
    }

    /// <summary>Iloczyn skalarny.</summary>
    public static double Dot(Vector a, Vector b) =>
        a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    /// <summary>Iloczyn wektorowy, układ prawoskrętny.</summary>
    public static Vector Cross(Vector a, Vector b) => new(
        a.Y * b.Z - a.Z * b.Y,
        a.Z * b.X - a.X * b.Z,
        a.X * b.Y - a.Y * b.X);

    public static Vector operator +(Vector a, Vector b) =>
        new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static Vector operator -(Vector a, Vector b) =>
        new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static Vector operator -(Vector a) => new(-a.X, -a.Y, -a.Z);

    public static Vector operator *(Vector a, double scale) =>
        new(a.X * scale, a.Y * scale, a.Z * scale);

    public static Vector operator *(double scale, Vector a) => a * scale;

    public static Vector operator /(Vector a, double divisor) =>
        a * (1 / divisor);

    /// <inheritdoc/>
    public override string ToString() => $"({X}, {Y}, {Z})";
}
