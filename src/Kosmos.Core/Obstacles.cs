using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Twarde rzeczy na powierzchni ciał: budynki i głazy.</summary>
/// <param name="content">Zawartość z modów.</param>
sealed class Obstacles(Content content)
{
    /// <summary>Model ustawiony w układzie ciała.</summary>
    /// <param name="Name">Nazwa modelu.</param>
    /// <param name="Model">Jego kształt.</param>
    /// <param name="Place">Początek układu modelu, m.</param>
    /// <param name="Along">Oś X modelu.</param>
    /// <param name="Up">Oś Y modelu.</param>
    /// <param name="Scale">Powiększenie.</param>
    public readonly record struct Solid(
        string Name, Model Model, Vector3D Place, Vector3D Along,
        Vector3D Up, double Scale)
    {
        Vector3D Aside => Cross(Along, Up);

        /// <summary>Czy kula wokół modelu dotyka podanej.</summary>
        public bool IsNear(Vector3D place, double reach)
        {
            Vector3D middle = ToBody(From(Model.Center));
            return (middle - place).Length < reach + Model.Radius * Scale;
        }

        /// <summary>
        /// Najbliższe miejsce na modelu, w układzie ciała; null = dalej niż
        /// reach.
        /// </summary>
        public Vector3D? Nearest(Vector3D place, double reach)
        {
            Vector3D off = (place - Place) / Scale;
            return Model.Tree.Nearest(
                new(Dot(off, Along), Dot(off, Up), Dot(off, Aside)),
                reach / Scale) is { } spot ? ToBody(spot) : null;
        }

        Vector3D ToBody(Vector3D spot) => Place + (Along * spot.X
            + Up * spot.Y + Aside * spot.Z) * Scale;
    }

    // Tak daleko od platformy jeszcze stoją jej budynki, m.
    const double SiteReach = 30_000;

    // Nad stołem tak blisko osi są tylko ramiona wieży i zaciski, m.
    const double ArmsReach = 11;

    /// <summary>
    /// Czy w tym miejscu są ramiona wieży albo zaciski, które przed startem
    /// się odsuwają.
    /// </summary>
    // shortcut: ramiona są miękkie zawsze, a na obrazie stoją w miejscu;
    // poruszyć je, gdy modele dostaną ruchome części.
    public static bool HasArmsAt(Body body, Vector3D spot) =>
        body.LaunchSites.Any(site =>
        {
            double deck = body.Radius + body.LevelOf(site) + site.Deck;
            Vector3D off = spot - site.Direction * deck;
            double above = Dot(off, site.Direction);
            return above > 0.3
                && (off - site.Direction * above).Length < ArmsReach;
        });

    readonly SiteGround sites = new(content);
    readonly RockField rocks = new();

    /// <summary>Co może dotknąć statku w tym miejscu.</summary>
    /// <param name="body">Ciało.</param>
    /// <param name="place">Podstawa statku w jego układzie, m.</param>
    /// <param name="reach">Promień, w którym szukać, m.</param>
    public List<Solid> Near(Body body, Vector3D place, double reach)
    {
        var found = new List<Solid>();
        void Add(
            string name, Vector3D at, Vector3D along, Vector3D up,
            double scale)
        {
            if (!content.Models.TryGetValue(name, out Model? model)) return;
            var solid = new Solid(name, model, at, along, up, scale);
            if (solid.IsNear(place, reach)) found.Add(solid);
        }

        LaunchSite[] close =
        [
            .. body.LaunchSites.Where(spot =>
                (spot.Direction * body.Radius - place).Length < SiteReach),
        ];
        foreach (LaunchSite spot in close)
            foreach (StandingBuilding it in sites.BuildingsOf(body, spot))
                Add(it.Model, it.Place, it.Along, it.Up, it.Scale);

        if (body.Relief is not { Rocks: > 0 }) return found;
        bool Free(Vector3D q) => !close.Any(spot => spot.Complex != null
            && sites.AreaOf(body, spot).Covers(q * place.Length));
        foreach (RockField.Rock it in rocks.Within(body, place, reach, Free))
            Add($"glaz-{it.Shape}", it.Place, it.Along, it.Up, it.Size);
        return found;
    }
}
