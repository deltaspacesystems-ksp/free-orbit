using System.Numerics;

namespace Kosmos;

/// <summary>
/// Jedna czasza spadochronu jako tkanina: siatka punktów, których nie da się
/// od siebie odciągnąć, a pcha je powietrze. Kształt, rozwijanie się
/// i kołysanie wynikają z ruchu, nie z nagranej animacji.
/// </summary>
/// <remarks>
/// Tylko obraz. Opór, który hamuje statek, liczy <see cref="Craft"/>, bo
/// musi wyjść tak samo na każdym komputerze.
/// </remarks>
sealed class Canopy
{
    /// <summary>Kliny wokół i pierścienie od szczytu do brzegu.</summary>
    public const int Gores = 20, Rings = 9;

    /// <summary>Promień rozłożonej tkaniny, m.</summary>
    public float Radius => radius;

    /// <summary>Punkty tkaniny; pierwszy to szczyt.</summary>
    public const int Points = 1 + Gores * Rings;

    /// <summary>Co ile klinów jest linka.</summary>
    public const int LineEvery = 1;

    const float Step = 1 / 240f;        // s
    const int MostSteps = 12;           // na klatkę
    const int Sweeps = 6;               // poprawki długości na krok
    const float Fabric = 0.06f;         // kg/m², nylon ze szwami
    const float Carried = 0.35f;        // powietrze jadące z czaszą, w R
    const float Spilled = 0.02f;        // ile tego zostaje po zgaszeniu
    const float Mortar = 25;            // m/s, tak wylatuje z pojemnika
    const float Inside = 1.1f;          // ciśnienie w czaszy, w naporach
    const float Flutter = 0.05f;        // opór zwiniętej tkaniny
    const float Crowding = 60;          // 1/s², odpychanie sąsiednich czasz

    readonly Vector3[] places = new Vector3[Points];
    readonly Vector3[] speeds = new Vector3[Points];    // względem powietrza
    readonly Vector3[] forces = new Vector3[Points];
    readonly Vector3[] before = new Vector3[Points];
    readonly float[] areas = new float[Points];
    readonly float radius, line;
    float left;                         // czas, którego nie starczyło na krok

    /// <summary>Wyrzuca zwiniętą czaszę z pojemnika.</summary>
    /// <param name="diameter">Średnica rozłożonej tkaniny, m.</param>
    /// <param name="flow">Prędkość statku względem powietrza, m/s.</param>
    /// <param name="aside">Kierunek, w którym odchyla się ta czasza.
    /// </param>
    public Canopy(float diameter, Vector3 flow, Vector3 aside)
    {
        radius = diameter / 2;
        line = 1.15f * diameter;
        Vector3 away = Vector3.Normalize(
            -Vector3.Normalize(flow) + 0.12f * aside);
        for (int i = 0; i < Points; i++)
        {
            (int ring, int gore) = PlaceOf(i);
            float turn = MathF.Tau * gore / Gores;
            // Lekko rozchylony rulon, żeby powietrze miało o co zaczepić.
            Vector3 spread = 0.02f * ring
                * (aside * MathF.Cos(turn)
                    + Vector3.Cross(aside, away) * MathF.Sin(turn));
            places[i] = away * (0.5f + 0.05f * (Rings - ring)) + spread;
            speeds[i] = flow + away * Mortar;
            float across = MathF.Tau * radius * ring / Rings / Gores;
            areas[i] = i == 0
                ? MathF.PI * radius * radius / (4 * Rings * Rings)
                : across * radius / Rings * (ring == Rings ? 0.5f : 1);
        }
    }

    /// <summary>Miejsca punktów względem zaczepu na statku, m, na osiach
    /// świata.</summary>
    public ReadOnlySpan<Vector3> Places => places;

    /// <summary>Środek czaszy, m.</summary>
    public Vector3 Middle => Average(places);

    static Vector3 Average(Vector3[] vectors)
    {
        Vector3 sum = default;
        foreach (Vector3 vector in vectors) sum += vector;
        return sum / vectors.Length;
    }

    /// <summary>Numer punktu.</summary>
    /// <param name="ring">Pierścień; 0 = szczyt.</param>
    /// <param name="gore">Klin, od -1 do <see cref="Gores"/>.</param>
    public static int At(int ring, int gore) => ring == 0
        ? 0 : 1 + (ring - 1) * Gores + (gore + Gores) % Gores;

    static (int Ring, int Gore) PlaceOf(int point) => point == 0
        ? (0, 0) : ((point - 1) / Gores + 1, (point - 1) % Gores);

    /// <summary>Powietrze i statek w tej klatce.</summary>
    /// <param name="Flow">Prędkość zaczepu względem powietrza, m/s.</param>
    /// <param name="Down">Grawitacja, m/s².</param>
    /// <param name="Density">Gęstość powietrza, kg/m³.</param>
    /// <param name="Height">Zaczep nad gruntem, m.</param>
    /// <param name="Filled">Napełnienie, 0 do 1; tak daleko puszcza linka
    /// na brzegu.</param>
    /// <param name="Resting">Statek już stoi, więc czasza gaśnie i opada.
    /// </param>
    public readonly record struct Surroundings(
        Vector3 Flow, Vector3 Down, float Density, float Height,
        float Filled, bool Resting);

    /// <summary>Przesuwa tkaninę w czasie.</summary>
    /// <param name="around">Powietrze i statek.</param>
    /// <param name="others">Środki pozostałych czasz.</param>
    /// <param name="seconds">Czas od poprzedniej klatki.</param>
    public void Move(
        in Surroundings around, ReadOnlySpan<Vector3> others, float seconds)
    {
        left = MathF.Min(left + seconds, MostSteps * Step);
        for (; left >= Step; left -= Step) Advance(around, others);
    }

    void Advance(in Surroundings around, ReadOnlySpan<Vector3> others)
    {
        PushFaces(around);
        // Tkanina jest lekka, ale rozpędza ze sobą powietrze. Zgaszona już
        // go nie niesie.
        float heavy = Fabric + Carried * radius * around.Density
            * (around.Resting ? Spilled : 1);
        Vector3 pull = around.Down * (Fabric / heavy)
            + AwayFrom(others, around.Filled) * Crowding;
        for (int i = 0; i < Points; i++)
        {
            Vector3 speed = speeds[i];
            Vector3 drag = speed
                * (-0.5f * Flutter * around.Density * speed.Length());
            speeds[i] += (pull + (forces[i] / areas[i] + drag) / heavy)
                * Step;
            before[i] = places[i];
            places[i] += (speeds[i] - around.Flow) * Step;
        }
        for (int i = 0; i < Sweeps; i++) HoldTogether(around.Filled);
        StayAbove(around);
        for (int i = 0; i < Points; i++)
            speeds[i] = (places[i] - before[i]) / Step + around.Flow;
    }

    // O ile i dokąd ustąpić sąsiednim czaszom, m.
    Vector3 AwayFrom(ReadOnlySpan<Vector3> others, float filled)
    {
        Vector3 middle = Middle, sum = default;
        float wide = 1.5f * radius * filled;
        foreach (Vector3 other in others)
        {
            Vector3 apart = middle - other;
            float gap = MathF.Max(apart.Length(), 0.1f);
            if (gap < wide) sum += apart / gap * (wide - gap);
        }
        return sum;
    }

    // Napór na każdy trójkąt: ciśnienie w środku i to, co wpada od spodu.
    void PushFaces(in Surroundings around)
    {
        Array.Clear(forces);
        Vector3 speed = Average(speeds);
        // Powietrze wchodzi tylko przez wylot zwrócony pod prąd.
        float mouth = -Vector3.Dot(places[0], speed)
            / MathF.Max(places[0].Length() * speed.Length(), 0.1f);
        float inside = 0.5f * around.Density * speed.LengthSquared()
            * (around.Resting ? 0 : Inside * Math.Clamp(mouth, 0, 1));
        Vector3 core = Middle * CoreShare;
        for (int ring = 0; ring < Rings; ring++)
            for (int gore = 0; gore < Gores; gore++)
            {
                int a = At(ring, gore), b = At(ring + 1, gore);
                int c = At(ring + 1, gore + 1), d = At(ring, gore + 1);
                PushFace(a, b, c, around.Density, inside, core);
                if (ring > 0)
                    PushFace(a, c, d, around.Density, inside, core);
            }
    }

    void PushFace(
        int a, int b, int c, float density, float inside, Vector3 core)
    {
        Vector3 across = Vector3.Cross(
            places[b] - places[a], places[c] - places[a]);
        float twice = across.Length();
        if (twice < 1e-6f) return;
        // Na zewnątrz czaszy, czyli od osi linek.
        Vector3 outward = across * Outside / twice;
        float along = Vector3.Dot(
            speeds[a] + speeds[b] + speeds[c], outward) / 3;
        // Podwinięty klin jest odwrócony, a ciśnienie ma go wypchnąć, nie
        // przytrzymać w środku.
        if (Vector3.Dot(outward, places[a] - core) < 0) inside = -inside;
        float pressure =
            inside - 0.5f * density * along * MathF.Abs(along);
        Vector3 third = outward * (pressure * twice / 6);
        forces[a] += third;
        forces[b] += third;
        forces[c] += third;
    }

    // Zwrot iloczynu wektorowego klinów, ustalony kolejnością punktów
    // w konstruktorze.
    const float Outside = 1;

    // Środek objętości czaszy leży niżej niż środek tkaniny.
    const float CoreShare = 0.92f;

    // Taśmy, tkanina i linki nie dają się rozciągnąć, ale zwijają się bez
    // oporu.
    void HoldTogether(float filled)
    {
        float along = radius / Rings;
        for (int ring = 1; ring <= Rings; ring++)
        {
            float across = MathF.Tau * along * ring / Gores;
            // Linka na brzegu puszcza wylot stopniowo.
            if (ring == Rings) across *= float.Lerp(0.12f, 0.9f, filled);
            float slanted = MathF.Sqrt(along * along + across * across);
            for (int gore = 0; gore < Gores; gore++)
            {
                int here = At(ring, gore);
                Tie(here, At(ring - 1, gore), along);
                Tie(here, At(ring, gore + 1), across);
                if (ring > 1) Tie(here, At(ring - 1, gore + 1), slanted);
            }
        }
        for (int gore = 0; gore < Gores; gore += LineEvery)
        {
            ref Vector3 edge = ref places[At(Rings, gore)];
            float length = edge.Length();
            if (length > line) edge *= line / length;
        }
    }

    void Tie(int one, int two, float longest)
    {
        Vector3 between = places[two] - places[one];
        float squared = between.LengthSquared();
        if (squared <= longest * longest) return;
        Vector3 shift =
            between * (0.5f - 0.5f * longest / MathF.Sqrt(squared));
        places[one] += shift;
        places[two] -= shift;
    }

    void StayAbove(in Surroundings around)
    {
        if (around.Height > 2 * line || around.Down == default) return;
        Vector3 up = -Vector3.Normalize(around.Down);
        for (int i = 0; i < Points; i++)
        {
            float depth = -around.Height - Vector3.Dot(places[i], up);
            if (depth <= 0) continue;
            places[i] += up * depth;
            // Po trawie tkanina prawie się nie ślizga.
            Vector3 slid = places[i] - before[i];
            places[i] -= 0.5f * (slid - up * Vector3.Dot(slid, up));
        }
    }
}
