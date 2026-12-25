namespace Kosmos;

/// <summary>
/// Sprawdza wartości z plików. Każda metoda rzuca
/// <see cref="InvalidDataException"/> z opisem dla autora moda.
/// </summary>
static class ContentRules
{
    /// <summary>Sprawdza całość: czy z tych danych da się zagrać.</summary>
    public static void CheckWhole(
        OrderedDictionary<string, Body> bodies,
        OrderedDictionary<string, Rocket> rockets)
    {
        Require(
            bodies.Count <= Content.MaxBodies,
            $"za dużo ciał: {bodies.Count}, limit to {Content.MaxBodies}");
        Require(
            bodies.Values.Any(b => b.Light != null),
            "żadne ciało nie świeci (brak \"light\")");
        Require(
            bodies.Values.Any(b => b.LaunchSites.Length > 0),
            "nie ma skąd startować (brak \"launchSites\")");
        int mapped = bodies.Values.Count(b => b.Maps != null);
        Require(
            mapped <= Content.MaxMapped,
            $"za dużo ciał z mapami: {mapped}, limit to {Content.MaxMapped}");
        Require(rockets.Count > 0, "nie ma żadnej rakiety");
        _ = new StarSystem(bodies);     // rzuca, gdy orbity są sprzeczne
    }

    /// <summary>Sprawdza jedno ciało.</summary>
    public static void Check(string file, Body body)
    {
        int looks = new object?[] { body.Light, body.Look, body.Maps }
            .Count(look => look != null);
        Require(
            looks == 1,
            $"{file}: potrzebne jest dokładnie jedno z pól "
            + "\"light\", \"look\" i \"maps\"");
        Require(
            body.LaunchSites.Length == 0 || body.Light == null,
            $"{file}: nie da się startować z gwiazdy");
        Require(
            body.Clouds == null || body.Atmosphere != null,
            $"{file}: chmury wymagają \"atmosphere\"");

        var range = new Ranges(file);
        range.Check("radius", body.Radius, 1e3, 1e10);
        range.Check("surfaceGravity", body.SurfaceGravity, 0.01, 1000);
        // Większe ziarno gubi dokładność w shaderze.
        if (body.Look is { } look)
            range.Check("look.seed", look.Seed, 0, 100);
        if (body.Orbit is { } orbit) Check(range, orbit, body.Radius);
        if (body.Spin is { } spin) Check(range, spin);
        Require(
            body.LaunchSites.All(site => site != null),
            $"{file}: puste miejsce startu");
        foreach (LaunchSite site in body.LaunchSites) Check(range, site);
        if (body.Atmosphere is { } air) Check(range, air, body.Radius);
        if (body.Clouds is { } clouds)
            Check(range, clouds, body.AtmosphereTop);
    }

    static void Check(Ranges range, BodyOrbit orbit, double radius)
    {
        range.Check("orbit.distance", orbit.Distance, radius, 1e14);
        range.Check("orbit.eccentricity", orbit.Eccentricity, 0, 0.95);
    }

    static void Check(Ranges range, Spin spin)
    {
        range.Check("długość spin.day", Math.Abs(spin.Day), 100, 1e10);
        range.Check("spin.phase", spin.Phase, -360, 360);
        range.Check("spin.tilt", spin.Tilt, 0, 180);
        range.Check("spin.winterAt", spin.WinterAt, -360, 360);
    }

    static void Check(Ranges range, LaunchSite site)
    {
        range.Check("launchSites.latitude", site.Latitude, -90, 90);
        range.Check("launchSites.longitude", site.Longitude, -180, 360);
    }

    static void Check(Ranges range, Atmosphere air, double radius)
    {
        range.Check("atmosphere.height", air.Height, 100, radius);
        range.Check(
            "atmosphere.scaleHeight", air.ScaleHeight, 10, air.Height);
        range.Check("atmosphere.density", air.Density, 0, 1000);
        range.Check("atmosphere.haze", air.Haze, 0, 1000);
        range.Check("atmosphere.ozone", air.Ozone, 0, 100);
        range.Check("atmosphere.wind", air.Wind, -500, 500);
        range.Check(
            "liczba wartości atmosphere.scatter", air.Scatter.Length, 3, 3);
        foreach (float value in air.Scatter)
            range.Check("atmosphere.scatter", value, 0, 1000);
    }

    static void Check(Ranges range, Clouds clouds, double atmosphereTop)
    {
        range.Check("clouds.top", clouds.Top, 100, atmosphereTop);
        range.Check("clouds.bottom", clouds.Bottom, 0, clouds.Top - 50);
        range.Check("clouds.coverage", clouds.Coverage, 0, 1);
        range.Check("clouds.extinction", clouds.Extinction, 0, 1);
        range.Check("clouds.cirrus", clouds.Cirrus, 0, 1);
        range.Check("clouds.bands", clouds.Bands, 0, 1);
    }

    /// <summary>Sprawdza jedną rakietę.</summary>
    public static void Check(string file, Rocket rocket)
    {
        var range = new Ranges(file);
        range.Check("dryMass", rocket.DryMass, 1, 1e9);
        range.Check("fuelMass", rocket.FuelMass, 0, 1e9);
        range.Check("thrust", rocket.Thrust, 0, 1e11);
        range.Check("isp", rocket.Isp, 1, 1e7);
        range.Check("dragArea", rocket.DragArea, 0, 1e5);
        range.Check("wingArea", rocket.WingArea, 0, 1e5);
        range.Check("heatLimit", rocket.HeatLimit, 300, 1e5);

        RocketLook look = rocket.Look;
        range.Check("look.radius", look.Radius, 0.05, 50);
        range.Check("look.tankLength", look.TankLength, 0.1, 500);
        range.Check("look.noseLength", look.NoseLength, 0.1, 500);
        range.Check("look.finSpan", look.FinSpan, 0, 50);
        range.Check("look.wingSpan", look.WingSpan, 0, 500);
        range.Check("look.wingChord", look.WingChord, 0, look.TankLength);
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    readonly record struct Ranges(string File)
    {
        // Warunek jest pozytywny, żeby NaN też odpadał.
        public void Check(string field, double value, double min, double max) =>
            Require(
                value >= min && value <= max,
                $"{File}: {field} = {value}, dozwolone {min} do {max}");
    }
}
