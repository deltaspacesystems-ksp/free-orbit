using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>
/// Grawitacja każdy z każdym, w układzie środka masy. Pierwsze cząstki, po
/// jednej na każdą wartość <see cref="Mu"/>, mają masę. Dalej są statki,
/// których masa jest pomijalna. Całkowanie: Runge-Kutta 4. rzędu.
/// </summary>
public sealed class NBody
{
    /// <summary>
    /// Dodaje do <paramref name="accelerations"/> (m/s²) to, co nie jest
    /// grawitacją: ciąg i siły aerodynamiczne.
    /// </summary>
    public delegate void Force(
        Vector3D[] positions,
        Vector3D[] velocities,
        Vector3D[] accelerations);

    /// <summary>G razy masa każdego ciała, m³/s².</summary>
    public readonly double[] Mu;

    /// <summary>
    /// Ciało spłaszczone przez obrót: jego grawitacja nie jest równa
    /// w każdą stronę, więc orbity bliskich księżyców powoli się obracają.
    /// </summary>
    /// <param name="Body">Numer ciała.</param>
    /// <param name="Bulge">
    /// Współczynnik J2 razy kwadrat promienia równika, m².
    /// </param>
    /// <param name="Pole">Kierunek osi obrotu.</param>
    public readonly record struct Oblate(
        int Body, double Bulge, Vector3D Pole);

    /// <summary>Spłaszczone ciała; reszta ciągnie jak punkty.</summary>
    public readonly Oblate[] Flattened;

    /// <summary>Położenia wszystkich cząstek, metry.</summary>
    public readonly Vector3D[] Positions;

    /// <summary>Prędkości wszystkich cząstek, m/s.</summary>
    public readonly Vector3D[] Velocities;

    /// <summary>Czas świata, sekundy od startu gry.</summary>
    public double Time;

    // Robocze tablice kroku: stan pośredni i suma ważona pochodnych.
    // Zakładane raz, żeby krok nic nie alokował.
    readonly Vector3D[] stagePositions, stageVelocities, accelerations;
    readonly Vector3D[] positionChange, velocityChange;

    // Położenia i przyspieszenia ciał, każda oś osobno i dopełnione do
    // pełnych czwórek, bo procesor liczy po cztery ciała naraz.
    const int Lanes = 4;
    readonly double[] xs, ys, zs, pullX, pullY, pullZ, masses;

    /// <summary>Tworzy układ; wszystko stoi w zerze.</summary>
    /// <param name="mu">G razy masa kolejnych ciał, m³/s².</param>
    /// <param name="crafts">Ile statków dopisać za ciałami.</param>
    /// <param name="flattened">Które ciała są spłaszczone.</param>
    public NBody(double[] mu, int crafts, Oblate[]? flattened = null)
    {
        Mu = mu;
        Flattened = flattened ?? [];
        int count = mu.Length + crafts;
        Positions       = new Vector3D[count];
        Velocities      = new Vector3D[count];
        stagePositions  = new Vector3D[count];
        stageVelocities = new Vector3D[count];
        accelerations   = new Vector3D[count];
        positionChange  = new Vector3D[count];
        velocityChange  = new Vector3D[count];
        int padded = (mu.Length + Lanes - 1) / Lanes * Lanes;
        (xs, ys, zs) =
            (new double[padded], new double[padded], new double[padded]);
        (pullX, pullY, pullZ) =
            (new double[padded], new double[padded], new double[padded]);
        masses = new double[padded];
        mu.CopyTo(masses, 0);
    }

    /// <summary>
    /// Kopiuje czas, ciała i tyle statków, ile się zmieści.
    /// </summary>
    public void CopyFrom(NBody other)
    {
        int count = Math.Min(Positions.Length, other.Positions.Length);
        Array.Copy(other.Positions, Positions, count);
        Array.Copy(other.Velocities, Velocities, count);
        Time = other.Time;
    }

    /// <summary>Przesuwa układ w czasie.</summary>
    /// <param name="seconds">
    /// Długość kroku; dokładny do <see cref="SafeStep"/>.
    /// </param>
    /// <param name="extra">Siły inne niż grawitacja albo null.</param>
    public void Step(double seconds, Force? extra = null)
    {
        Positions.CopyTo(stagePositions, 0);
        Velocities.CopyTo(stageVelocities, 0);
        Array.Clear(positionChange);
        Array.Clear(velocityChange);

        for (int stage = 0; stage < 4; stage++)
        {
            Accelerate();
            extra?.Invoke(stagePositions, stageVelocities, accelerations);
            double weight = stage is 1 or 2 ? seconds / 3 : seconds / 6;
            double toNextStage = stage == 2 ? seconds : seconds / 2;
            AddStage(weight, toNextStage);
        }

        for (int i = 0; i < Positions.Length; i++)
        {
            Positions[i]  += positionChange[i];
            Velocities[i] += velocityChange[i];
        }
        Time += seconds;
    }

    void AddStage(double weight, double toNextStage)
    {
        for (int i = 0; i < Positions.Length; i++)
        {
            Vector3D velocity = stageVelocities[i];
            positionChange[i] += velocity * weight;
            velocityChange[i] += accelerations[i] * weight;
            stagePositions[i]  = Positions[i] + velocity * toNextStage;
            stageVelocities[i] =
                Velocities[i] + accelerations[i] * toNextStage;
        }
    }

    void Accelerate()
    {
        Spread(stagePositions);
        Array.Clear(pullX);
        Array.Clear(pullY);
        Array.Clear(pullZ);
        for (int i = 0; i < stagePositions.Length; i++)
        {
            // Ciała ciągną się nawzajem, więc każdą parę liczy się raz;
            // statki tylko dają się ciągnąć.
            bool heavy = i < Mu.Length;
            accelerations[i] = PullFrom(
                heavy ? i : Mu.Length, stagePositions[i], heavy ? Mu[i] : 0);
        }
        for (int i = 0; i < Mu.Length; i++)
            accelerations[i] += new Vector3D(pullX[i], pullY[i], pullZ[i]);
        foreach (Oblate planet in Flattened) Flatten(planet);
    }

    // Poprawka J2: wyraz potencjału po zwykłym mu/r.
    void Flatten(Oblate planet)
    {
        int center = planet.Body;
        Vector3D reaction = default;
        for (int i = 0; i < stagePositions.Length; i++)
        {
            if (i == center) continue;
            Vector3D from = stagePositions[i] - stagePositions[center];
            double squared = Dot(from, from), share = planet.Bulge / squared;
            // Dalej poprawka ginie w zaokrągleniach.
            if (share < 1e-13) continue;
            double up = Dot(from, planet.Pole);
            Vector3D pull =
                (from * (5 * up * up / squared - 1) - planet.Pole * (2 * up))
                * (1.5 * share / (squared * Math.Sqrt(squared)));
            accelerations[i] += pull * Mu[center];
            if (i < Mu.Length) reaction -= pull * Mu[i];
        }
        accelerations[center] += reaction;
    }

    void Spread(Vector3D[] places)
    {
        // Miejsca dopełnienia zostają w nieskończoności, więc nie ciągną
        // i nie skracają kroku.
        Array.Fill(xs, double.PositiveInfinity);
        for (int i = 0; i < Mu.Length; i++)
            (xs[i], ys[i], zs[i]) = (places[i].X, places[i].Y, places[i].Z);
    }

    // Przyspieszenie w here od pierwszych count ciał. Im samym dopisuje
    // przeciwne, od ciała o masie own.
    Vector3D PullFrom(int count, Vector3D here, double own)
    {
        ref double x = ref MemoryMarshal.GetArrayDataReference(xs);
        ref double y = ref MemoryMarshal.GetArrayDataReference(ys);
        ref double z = ref MemoryMarshal.GetArrayDataReference(zs);
        ref double mass = ref MemoryMarshal.GetArrayDataReference(masses);
        ref double px = ref MemoryMarshal.GetArrayDataReference(pullX);
        ref double py = ref MemoryMarshal.GetArrayDataReference(pullY);
        ref double pz = ref MemoryMarshal.GetArrayDataReference(pullZ);
        var hereX = Vector256.Create(here.X);
        var hereY = Vector256.Create(here.Y);
        var hereZ = Vector256.Create(here.Z);
        var ownMass = Vector256.Create(own);
        Vector256<double> sumX = default, sumY = default, sumZ = default;
        int whole = count & -Lanes;
        for (nuint j = 0; j < (nuint)whole; j += Lanes)
        {
            var toX = Vector256.LoadUnsafe(ref x, j) - hereX;
            var toY = Vector256.LoadUnsafe(ref y, j) - hereY;
            var toZ = Vector256.LoadUnsafe(ref z, j) - hereZ;
            var squared = toX * toX + toY * toY + toZ * toZ;
            var pull = Vector256<double>.One
                / (squared * Vector256.Sqrt(squared));
            var strength = Vector256.LoadUnsafe(ref mass, j) * pull;
            sumX += toX * strength;
            sumY += toY * strength;
            sumZ += toZ * strength;
            if (own == 0) continue;
            var back = ownMass * pull;
            (Vector256.LoadUnsafe(ref px, j) - toX * back)
                .StoreUnsafe(ref px, j);
            (Vector256.LoadUnsafe(ref py, j) - toY * back)
                .StoreUnsafe(ref py, j);
            (Vector256.LoadUnsafe(ref pz, j) - toZ * back)
                .StoreUnsafe(ref pz, j);
        }
        var sum = new Vector3D(Total(sumX), Total(sumY), Total(sumZ));
        for (int j = whole; j < count; j++)
        {
            Vector3D to = new Vector3D(xs[j], ys[j], zs[j]) - here;
            double pull = 1 / Cubed(to);
            sum += to * (masses[j] * pull);
            pullX[j] -= to.X * (own * pull);
            pullY[j] -= to.Y * (own * pull);
            pullZ[j] -= to.Z * (own * pull);
        }
        return sum;
    }

    // Vector256.Sum dodaje na każdym procesorze w innej kolejności, a od
    // niej zależy ostatni bit.
    static double Total(Vector256<double> four) =>
        four[0] + four[1] + (four[2] + four[3]);

    static double Cubed(Vector3D v)
    {
        double squared = Dot(v, v);
        return squared * Math.Sqrt(squared);
    }

    /// <summary>
    /// Najdłuższy krok w sekundach, przy którym błąd jest pomijalny: 1/50
    /// najkrótszego czasu obiegu w układzie, podzielonego przez 2π.
    /// </summary>
    public double SafeStep()
    {
        Spread(Positions);
        double shortest = double.MaxValue;
        for (int i = 0; i < Positions.Length; i++)
        {
            bool heavy = i < Mu.Length;
            shortest = Math.Min(shortest, ShortestPeriod(
                heavy ? i : Mu.Length, Positions[i], heavy ? Mu[i] : 0));
        }
        return shortest < double.MaxValue ? 0.02 * Math.Sqrt(shortest) : 1;
    }

    // Najmniejszy sześcian odległości podzielony przez masę pary, s².
    double ShortestPeriod(int count, Vector3D here, double own)
    {
        ref double x = ref MemoryMarshal.GetArrayDataReference(xs);
        ref double y = ref MemoryMarshal.GetArrayDataReference(ys);
        ref double z = ref MemoryMarshal.GetArrayDataReference(zs);
        ref double mass = ref MemoryMarshal.GetArrayDataReference(masses);
        var hereX = Vector256.Create(here.X);
        var hereY = Vector256.Create(here.Y);
        var hereZ = Vector256.Create(here.Z);
        var ownMass = Vector256.Create(own);
        var least = Vector256.Create(double.MaxValue);
        int whole = count & -Lanes;
        for (nuint j = 0; j < (nuint)whole; j += Lanes)
        {
            var toX = Vector256.LoadUnsafe(ref x, j) - hereX;
            var toY = Vector256.LoadUnsafe(ref y, j) - hereY;
            var toZ = Vector256.LoadUnsafe(ref z, j) - hereZ;
            var squared = toX * toX + toY * toY + toZ * toZ;
            least = Vector256.Min(
                least,
                squared * Vector256.Sqrt(squared)
                    / (Vector256.LoadUnsafe(ref mass, j) + ownMass));
        }
        double shortest = double.MaxValue;
        for (int lane = 0; lane < Lanes; lane++)
            shortest = Math.Min(shortest, least[lane]);
        for (int j = whole; j < count; j++)
            shortest = Math.Min(
                shortest,
                Cubed(new Vector3D(xs[j], ys[j], zs[j]) - here)
                    / (masses[j] + own));
        return shortest;
    }

    /// <summary>
    /// Energia ciał z masą, razy G. Bez sił zewnętrznych powinna być stała;
    /// pilnuje tego <see cref="SelfCheck"/>.
    /// </summary>
    public double Energy()
    {
        double energy = 0;
        for (int i = 0; i < Mu.Length; i++)
        {
            energy += 0.5 * Mu[i] * Dot(Velocities[i], Velocities[i]);
            for (int j = 0; j < i; j++)
                energy -= Mu[i] * Mu[j]
                    / (Positions[i] - Positions[j]).Length;
        }
        foreach (Oblate planet in Flattened)
            for (int i = 0; i < Mu.Length; i++)
            {
                if (i == planet.Body) continue;
                Vector3D from = Positions[i] - Positions[planet.Body];
                double up = Dot(from, planet.Pole) / from.Length;
                energy += Mu[i] * Mu[planet.Body] * planet.Bulge
                    * (3 * up * up - 1) / (2 * Cubed(from));
            }
        return energy;
    }
}
