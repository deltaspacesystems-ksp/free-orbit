using System.Numerics;

namespace Kosmos;

/// <summary>Kto rzuca cień na którą mapę.</summary>
enum ShadowMap
{
    /// <summary>Dokładna, tylko statek gracza.</summary>
    Craft,

    /// <summary>Wszystkie budynki i statki obok.</summary>
    Site,

    /// <summary>To samo, ale dokładniej i tylko wokół statku gracza.
    /// </summary>
    Near,
}

/// <summary>
/// Modele do narysowania w jednej klatce. Co klatkę zaczyna się od pustej.
/// </summary>
sealed class ModelList
{
    /// <summary>Najwięcej modeli naraz.</summary>
    public const int Most = 4096;

    // Promień okolicy statku z dokładnym cieniem i odległość, z której może
    // na nią padać cień wieży, m.
    const double NearRadius = 150, NearReach = 900;

    // Model mniejszy niż tyle pikseli znika.
    const double SmallestSeen = 0.7;

    /// <summary>Jeden model, jak ModelInstance w models.glsl.</summary>
    public struct Instance
    {
        /// <summary>Względem kamery, m.</summary>
        public Vector3 Place;
        /// <summary>Powiększenie.</summary>
        public float Scale;
        /// <summary>Z układu modelu do świata.</summary>
        public Quaternion Rotation;
        /// <summary>Mnoży barwy modelu.</summary>
        public Vector3 Tint;
        /// <summary>Temperatura powierzchni, K.</summary>
        public float Heat;
        /// <summary>Podświetlenie po najechaniu, 0 albo 1.</summary>
        public float Marked;
        /// <summary>Los, żeby jednakowe modele miały inne zabrudzenia.</summary>
        public float Seed;
        /// <summary>1 = należy do statku gracza.</summary>
        public float Own;
        /// <summary>Wysokość, poniżej której odchyla się dysza albo lotka,
        /// m.</summary>
        public float Pivot;
        /// <summary>O ile idzie w bok (X i Z) na metr w dół.</summary>
        public Vector2 Swivel;
        /// <summary>To samo w koło, na metr od osi.</summary>
        public float Twist;
        /// <summary>O ile wyżej jest zawias na metr od kadłuba.</summary>
        public float Slope;
    }

    /// <summary>
    /// Model i to, które mapy ma oprócz obrazu. Pixel to wielkość punktu
    /// ekranu na najbliższym brzegu modelu, m.
    /// </summary>
    public readonly record struct Entry(
        int Model, ShadowMap Shadow, bool Seen, bool Near, Instance Instance,
        float Pixel)
    {
        /// <summary>Czy rzuca cień na tę mapę.</summary>
        public bool Shades(ShadowMap map) =>
            map == ShadowMap.Near ? Near : map == Shadow;
    }

    readonly List<Entry> entries = [];

    /// <summary>Siatki, które w tej klatce zmieniły kształt.</summary>
    public List<(int Model, byte[] Vertices)> Reshaped { get; } = [];

    readonly Vector4[] shadows = new Vector4[3];
    View view;
    double pixelAngle;

    /// <summary>Ułożone tak, że jednakowe modele stoją obok siebie.</summary>
    public IReadOnlyList<Entry> Entries => entries;

    /// <summary>
    /// Kula, którą obejmuje każda mapa cieni: XYZ środek względem kamery, W
    /// promień; 0 = nic nie rzuca cienia.
    /// </summary>
    public ReadOnlySpan<Vector4> Shadows => shadows;

    /// <summary>Zaczyna nową klatkę.</summary>
    /// <param name="view">Kamera.</param>
    /// <param name="pixelAngle">Kąt widzenia piksela, rad.</param>
    public void Begin(in View view, double pixelAngle)
    {
        entries.Clear();
        Reshaped.Clear();
        shadows.AsSpan().Clear();
        (this.view, this.pixelAngle) = (view, pixelAngle);
    }

    /// <summary>Wskazuje, gdzie cienie mają być dokładne.</summary>
    /// <param name="place">Środek okolicy względem kamery, m.</param>
    public void LookClosely(Vector3D place) =>
        shadows[(int)ShadowMap.Near] =
            new(place.ToSingle(), (float)NearRadius);

    /// <summary>Dodaje model.</summary>
    /// <param name="number">Numer modelu na karcie.</param>
    /// <param name="model">Model, dla jego rozmiarów.</param>
    /// <param name="place">Położenie względem kamery, m.</param>
    /// <param name="instance">
    /// Reszta opisu; <see cref="Instance.Place"/> wypełnia ta metoda.
    /// </param>
    /// <param name="shadow">Na którą mapę cieni trafia.</param>
    public void Add(
        int number, Model model, Vector3D place, Instance instance,
        ShadowMap shadow)
    {
        if (entries.Count == Most) return;
        double radius = model.Radius * instance.Scale;
        Vector3D center = place + Turning.Rotate(
            instance.Rotation, Vector3D.From(model.Center))
            * instance.Scale;
        double distance = center.Length;
        if (radius < 0.5 * SmallestSeen * pixelAngle * distance) return;
        instance.Place = place.ToSingle();
        entries.Add(new(
            number, shadow, Sees(center, radius), false, instance,
            (float)(Math.Max(distance - radius, 0) * pixelAngle)));
        if (shadow != ShadowMap.Near)
            Cover(
                ref shadows[(int)shadow], center.ToSingle(), (float)radius);
    }

    /// <summary>Kończy klatkę; dopiero potem czytać listę.</summary>
    public void Finish()
    {
        Vector4 near = shadows[(int)ShadowMap.Near];
        var middle = new Vector3(near.X, near.Y, near.Z);
        for (int i = 0; i < entries.Count; i++)
            entries[i] = entries[i] with
            {
                Near = near.W > 0 && entries[i].Shadow != ShadowMap.Craft
                    && Vector3.Distance(entries[i].Instance.Place, middle)
                        < NearRadius + NearReach,
            };
        entries.Sort((a, b) =>
            (a.Model, a.Shadow, !a.Seen, !a.Near, a.Pixel).CompareTo(
                (b.Model, b.Shadow, !b.Seen, !b.Near, b.Pixel)));
    }

    bool Sees(Vector3D center, double radius)
    {
        double depth = Vector3D.Dot(center, view.Forward);
        bool Within(Vector3D aside, double tan) =>
            Math.Abs(Vector3D.Dot(center, aside))
                <= Math.Max(depth, 0) * tan
                    + radius * Math.Sqrt(1 + tan * tan);
        return depth > -radius
            && Within(view.Right, view.TanX) && Within(view.Up, view.TanY);
    }

    // Najmniejsza kula obejmująca dwie inne.
    static void Cover(ref Vector4 sphere, Vector3 center, float radius)
    {
        Vector3 old = new(sphere.X, sphere.Y, sphere.Z);
        float apart = Vector3.Distance(old, center);
        if (sphere.W == 0 || apart + sphere.W <= radius)
            sphere = new(center, radius);
        else if (apart + radius > sphere.W)
        {
            float grown = (apart + radius + sphere.W) / 2;
            sphere = new(
                old + (center - old) * ((grown - sphere.W) / apart), grown);
        }
    }
}
