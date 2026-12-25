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

    /// <summary>Tworzy układ; wszystko stoi w zerze.</summary>
    /// <param name="mu">G razy masa kolejnych ciał, m³/s².</param>
    /// <param name="crafts">Ile statków dopisać za ciałami.</param>
    public NBody(double[] mu, int crafts)
    {
        Mu = mu;
        int count = mu.Length + crafts;
        Positions       = new Vector3D[count];
        Velocities      = new Vector3D[count];
        stagePositions  = new Vector3D[count];
        stageVelocities = new Vector3D[count];
        accelerations   = new Vector3D[count];
        positionChange  = new Vector3D[count];
        velocityChange  = new Vector3D[count];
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
        for (int i = 0; i < stagePositions.Length; i++)
        {
            Vector3D sum = default;
            for (int j = 0; j < Mu.Length; j++)
            {
                if (i == j) continue;
                Vector3D toBody = stagePositions[j] - stagePositions[i];
                sum += toBody * (Mu[j] / Cubed(toBody));
            }
            accelerations[i] = sum;
        }
    }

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
        double shortest = double.MaxValue;
        for (int i = 0; i < Positions.Length; i++)
        {
            double own = i < Mu.Length ? Mu[i] : 0;
            for (int j = 0; j < Mu.Length; j++)
            {
                if (i == j) continue;
                double cubed = Cubed(Positions[j] - Positions[i]);
                shortest = Math.Min(shortest, cubed / (Mu[j] + own));
            }
        }
        return shortest < double.MaxValue ? 0.02 * Math.Sqrt(shortest) : 1;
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
        return energy;
    }
}
