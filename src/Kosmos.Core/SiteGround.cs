namespace Kosmos;

/// <summary>
/// Budynki kosmodromów postawione na gruncie. Obraz i zderzenia biorą je
/// stąd, więc zawsze stoją w tym samym miejscu.
/// </summary>
/// <param name="content">Zawartość z modów.</param>
sealed class SiteGround(Content content)
{
    readonly Dictionary<LaunchSite, StandingBuilding[]> standing = [];
    readonly Dictionary<LaunchSite, BuiltArea> areas = [];

    /// <summary>Budynki miejsca startu; puste = goły grunt.</summary>
    public StandingBuilding[] BuildingsOf(Body body, LaunchSite spot)
    {
        if (spot.Complex is not { } name) return [];
        if (!standing.TryGetValue(spot, out StandingBuilding[]? buildings))
            standing[spot] = buildings = StandingBuilding.Of(
                body, spot, content.Sites[name.ToLowerInvariant()]);
        return buildings;
    }

    /// <summary>Mapa zabudowy miejsca startu.</summary>
    public BuiltArea AreaOf(Body body, LaunchSite spot)
    {
        if (!areas.TryGetValue(spot, out BuiltArea? area))
            areas[spot] = area = new(
                body, spot, BuildingsOf(body, spot), content.Models);
        return area;
    }
}
