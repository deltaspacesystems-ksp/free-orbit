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
        OrderedDictionary<string, Rocket> rockets,
        OrderedDictionary<string, Site> sites)
    {
        foreach (var (id, body) in bodies)
            foreach (LaunchSite spot in body.LaunchSites)
                Require(
                    spot.Complex is not { } name
                        || sites.ContainsKey(name.ToLowerInvariant()),
                    $"bodies/{id}.json: there is no file "
                    + $"sites/{spot.Complex}.json");
        Require(
            bodies.Count <= Content.MaxBodies,
            $"too many bodies: {bodies.Count}, "
                + $"the limit is {Content.MaxBodies}");
        Require(
            bodies.Values.Any(b => b.Light != null),
            "no body shines (\"light\" is missing)");
        Require(
            bodies.Values.Any(b => b.LaunchSites.Length > 0),
            "there is nowhere to launch from (\"launchSites\" is missing)");
        Require(rockets.Count > 0, "there is no rocket");
        _ = new StarSystem(bodies);     // rzuca, gdy orbity są sprzeczne
    }

    /// <summary>Sprawdza budynki kosmodromu.</summary>
    public static void Check(string file, Site site)
    {
        var range = new Ranges(file);
        const double far = 25_000;
        Require(
            site.Buildings.Sum(building => building.Count)
                <= Content.MaxBuildings,
            $"{file}: too many buildings, the limit is {Content.MaxBuildings}");
        foreach (Building building in site.Buildings)
        {
            range.Check("east", building.East, -far, far);
            range.Check("north", building.North, -far, far);
            range.Check("up", building.Up, -100, 1000);
            range.Check("turn", building.Turn, -360, 360);
            range.Check("scale", building.Scale, 0.01, 100);
            range.Check("stepEast", building.StepEast, -far, far);
            range.Check("stepNorth", building.StepNorth, -far, far);
        }
    }

    /// <summary>Sprawdza jedno ciało.</summary>
    public static void Check(string file, Body body)
    {
        int looks = new object?[] { body.Light, body.Look, body.Maps }
            .Count(look => look != null);
        Require(
            looks == 1,
            $"{file}: exactly one of these fields is needed: "
            + "\"light\", \"look\" or \"maps\"");
        Require(
            body.Color == null || body.Maps != null,
            $"{file}: \"color\" only works together with \"maps\"");
        Require(
            body.LaunchSites.Length == 0 || body.Light == null,
            $"{file}: a star cannot have launch sites");
        Require(
            body.Clouds == null || body.Atmosphere != null,
            $"{file}: clouds need an \"atmosphere\"");

        var range = new Ranges(file);
        range.Check("radius", body.Radius, 100, 1e10);
        range.Check("surfaceGravity", body.SurfaceGravity, 1e-6, 1000);
        range.Check("oblateness", body.Oblateness, 0, 0.1);
        // Większe ziarno gubi dokładność w shaderze.
        if (body.Look is { } look)
            range.Check("look.seed", look.Seed, 0, 100);
        if (body.Orbit is { } orbit) Check(range, orbit, body.Radius);
        if (body.Spin is { } spin) Check(range, spin);
        Require(
            body.LaunchSites.All(site => site != null),
            $"{file}: empty launch site");
        foreach (LaunchSite site in body.LaunchSites) Check(range, site);
        if (body.Relief is { } relief) Check(range, relief);
        Require(
            (body.Ground == GroundKind.Gas) == (body.Gas != null),
            $"{file}: \"gas\" must come with \"ground\": \"gas\"");
        if (body.Gas is { } gas) Check(range, gas, body);
        Require(
            body.Deck == null || body.Gas == null && body.Clouds == null,
            $"{file}: \"deck\" does not mix with \"gas\" or \"clouds\"");
        if (body.Deck is { } deck)
        {
            range.Check("deck.top", deck.Top, 200, body.AtmosphereTop);
            range.Check("deck.bottom", deck.Bottom, 0, deck.Top - 100);
            range.Check("deck.depth", deck.Depth, 0.1, 1000);
        }
        if (body.Rings is { } rings)
        {
            range.Check(
                "rings.inner", rings.Inner, body.Radius, rings.Outer);
            range.Check("rings.outer", rings.Outer, rings.Inner, 1e12);
            range.Check("rings.thickness", rings.Thickness, 100, 1e5);
        }
        if (body.Atmosphere is { } air) Check(range, air, body.Radius);
        if (body.Clouds is { } clouds)
            Check(range, clouds, body.AtmosphereTop);
    }

    static void Check(Ranges range, BodyOrbit orbit, double radius)
    {
        range.Check("orbit.distance", orbit.Distance, radius, 1e14);
        range.Check("orbit.eccentricity", orbit.Eccentricity, 0, 0.999);
        range.Check("orbit.node", orbit.Node, -360, 360);
        range.Check("orbit.periapsis", orbit.Periapsis, -360, 360);
    }

    static void Check(Ranges range, GasLayers gas, Body body)
    {
        range.Check(
            "gas.cloudTop", gas.CloudTop, 100, body.AtmosphereTop);
        range.Check(
            "gas.cloudBottom", gas.CloudBottom, gas.Floor,
            gas.CloudTop - 100);
        range.Check("gas.depth", gas.Depth, 1, 1000);
        range.Check("gas.floor", gas.Floor, -0.1 * body.Radius, 0);
        foreach (LaunchSite site in body.LaunchSites)
            range.Check("launchSites.orbit", site.Orbit, 1, 1e12);
        if (gas.Storms is { } storms) Check(range, storms, body.Radius);
    }

    static void Check(Ranges range, GasStorms storms, double radius)
    {
        range.Check("gas.storms.jet", storms.Jet, -1000, 1000);
        range.Check("gas.storms.contrast", storms.Contrast, 0, 1);
        range.Check("gas.storms.thunderFrom", storms.ThunderFrom, 0, 90);
        range.Check(
            "gas.storms.thunderTo", storms.ThunderTo, storms.ThunderFrom, 90);
        range.Check("gas.storms.thunderShare", storms.ThunderShare, 0, 1);
        if (storms.Spot is not { } spot) return;
        range.Check("gas.storms.spot.latitude", spot.Latitude, -90, 90);
        range.Check("gas.storms.spot.longitude", spot.Longitude, -180, 180);
        range.Check(
            "gas.storms.spot.width", spot.Width, 1000, 0.5 * radius);
        range.Check(
            "gas.storms.spot.height", spot.Height, 1000, 0.5 * radius);
        range.Check("gas.storms.spot.thunder", spot.Thunder, 0, 1);
    }

    static void Check(Ranges range, Spin spin)
    {
        range.Check("length of spin.day", Math.Abs(spin.Day), 100, 1e10);
        range.Check("spin.phase", spin.Phase, -360, 360);
        range.Check("spin.tilt", spin.Tilt, 0, 180);
        range.Check("spin.winterAt", spin.WinterAt, -360, 360);
    }

    static void Check(Ranges range, Relief relief)
    {
        range.Check("relief.craters", relief.Craters, 0, 2);
        range.Check("relief.hills", relief.Hills, 0, 2);
        range.Check("relief.rocks", relief.Rocks, 0, 1);
    }

    static void Check(Ranges range, LaunchSite site)
    {
        range.Check("launchSites.latitude", site.Latitude, -90, 90);
        range.Check("launchSites.longitude", site.Longitude, -180, 360);
        range.Check("launchSites.clear", site.Clear, 20, 20_000);
        range.Check("launchSites.runway", site.Runway ?? 0, 0, 360);
        range.Check("launchSites.deck", site.Deck, 0, 200);
        range.Check("launchSites.deckRadius", site.DeckRadius, 0.1, 200);
    }

    static void Check(Ranges range, Atmosphere air, double radius)
    {
        range.Check("atmosphere.height", air.Height, 100, radius);
        range.Check(
            "atmosphere.scaleHeight", air.ScaleHeight, 10, air.Height);
        range.Check("atmosphere.density", air.Density, 0, 1000);
        Check(range, air.Layers, air.Height);
        range.Check("atmosphere.haze", air.Haze, 0, 1000);
        range.Check("atmosphere.ozone", air.Ozone, 0, 100);
        range.Check("atmosphere.wind", air.Wind, -500, 500);
        range.Check(
            "number of atmosphere.scatter values", air.Scatter.Length, 3, 3);
        foreach (float value in air.Scatter)
            range.Check("atmosphere.scatter", value, 0, 1000);
        if (air.Mist is { } mist)
        {
            range.Check(
                "atmosphere.mist.altitude", mist.Altitude, 100, air.Height);
            range.Check("atmosphere.mist.depth", mist.Depth, 0, 10);
        }
        if (air.Dust is not { } dust) return;
        range.Check("atmosphere.dust.depth", dust.Depth, 0, 100);
        if (dust.Storms is not { } storms) return;
        range.Check("atmosphere.dust.storms.depth", storms.Depth, 0, 100);
        range.Check("atmosphere.dust.storms.every", storms.Every, 1, 1e6);
        range.Check("atmosphere.dust.storms.year", storms.Year, 1e5, 1e12);
        range.Check("atmosphere.dust.storms.season", storms.Season, 0, 1);
    }

    static void Check(Ranges range, AirLayer[] layers, double top)
    {
        range.Check("number of atmosphere.layers", layers.Length, 0, 32);
        double least = 0, most = 0;     // pierwsza zaczyna się przy gruncie
        foreach (AirLayer? layer in layers)
        {
            Require(layer != null, $"{range.File}: empty air layer");
            range.Check(
                "atmosphere.layers.from", layer!.From, least, most);
            range.Check(
                "atmosphere.layers.temperature", layer.Temperature, 1, 1e5);
            (least, most) = (layer.From + 1, top);
        }
    }

    static void Check(Ranges range, Clouds clouds, double atmosphereTop)
    {
        range.Check("clouds.top", clouds.Top, 100, atmosphereTop);
        range.Check("clouds.bottom", clouds.Bottom, 0, clouds.Top - 50);
        range.Check("clouds.coverage", clouds.Coverage, 0, 1);
        range.Check("clouds.extinction", clouds.Extinction, 0, 1);
        range.Check("clouds.cirrus", clouds.Cirrus, 0, 1);
        range.Check("clouds.bands", clouds.Bands, 0, 1);
        range.Check("clouds.cirrusSouth", clouds.CirrusSouth, -90, 90);
        range.Check("clouds.cirrusNorth", clouds.CirrusNorth, -90, 90);
    }

    /// <summary>Sprawdza jedną część.</summary>
    public static void Check(string file, PartType part)
    {
        var range = new Ranges(file);
        range.Check("length", part.Length, 0, 200);
        range.Check("radius", part.Radius, 0, 50);
        range.Check("mass", part.Mass, 0.1, 1e8);
        range.Check("fuel", part.Fuel, 0, 1e9);
        range.Check("thrust", part.Thrust, 0, 1e10);
        range.Check("isp", part.Isp, part.Thrust > 0 ? 1 : 0, 1e7);
        range.Check("exit", part.Exit, 0, 20);
        range.Check("gimbal", part.Gimbal ?? 0, 0, 45);
        if (part.Nozzles.Length > Flames.MostNozzles
            || part.Nozzles.Any(place => place is not { Length: 3 }
                || place.Any(n => !(Math.Abs(n) <= 50))))
            throw new InvalidDataException(
                "nozzles is at most 10 places [x, y, z] within 50 m");
        range.Check("openDrag", part.OpenDrag, 0, 1e5);
        range.Check(
            "canopies", part.Canopies, 1, Chutes.MostCanopies);
        range.Check("charge", part.Charge, 0, 1e9);
        range.Check("power", part.Power, -1e7, 1e7);
        range.Check("volts", part.Volts, 1, 1e5);
        range.Check("fuelRate", part.FuelRate, 0, 100);
        range.Check("halfLife", part.HalfLife, 0, 1e10);
        range.Check("wingArea", part.WingArea, 0, 1e4);
        range.Check("finSpan", part.FinSpan, 0, 50);
        range.Check("flap", part.Flap, 0, 1);
        range.Check("deflection", part.Deflection, 0.1, 45);
        range.Check("jet", part.Jet, 0, 1e6);
        range.Check("jetIsp", part.JetIsp, 10, 1e4);
        range.Check("monopropellant", part.Monopropellant, 0, part.Mass);
        range.Check("wheelTorque", part.WheelTorque, 0, 1e6);
        range.Check("wheelMomentum", part.WheelMomentum, 0, 1e8);
        range.Check("topMach", part.TopMach, 0, 25);
        foreach (double place in part.LiftAt.Concat(part.Hinge))
            range.Check("liftAt and hinge", place, -50, 50);
        if (part.Wheel is { } wheel)
        {
            Require(
                wheel.Length == 3, $"{file}: wheel is three numbers");
            range.Check("wheel", wheel[0], -50, 50);
            range.Check("wheel", wheel[1], -50, 50);
            range.Check("wheel radius", wheel[2], 0.02, 5);
        }
        range.Check("heatLimit", part.HeatLimit, 300, 1e5);
    }

    /// <summary>Sprawdza jedną rakietę.</summary>
    public static void Check(string file, Rocket rocket)
    {
        Require(
            Array.TrueForAll(rocket.Parts, part => part?.Part != null),
            $"{file}: empty part");
        // Reszta wychodzi z części, które mają własne granice.
        if (rocket.Look == null)
        {
            Require(
                rocket.Parts.Length > 0,
                $"{file}: \"parts\" or \"look\" is missing");
            return;
        }
        var range = new Ranges(file);
        range.Check("dryMass", rocket.DryMass, 1, 1e9);
        range.Check("fuelMass", rocket.FuelMass, 0, 1e9);
        range.Check("thrust", rocket.Thrust, 0, 1e11);
        range.Check("isp", rocket.Isp, 1, 1e7);
        range.Check("dragArea", rocket.DragArea, 0, 1e5);
        range.Check("wingArea", rocket.WingArea, 0, 1e5);
        range.Check("heatLimit", rocket.HeatLimit, 300, 1e5);
        range.Check("sideLimit", rocket.SideLimit, 1, 1e12);
        range.Check("dryCenter", rocket.DryCenter, 0.05, 0.95);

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
                $"{File}: {field} = {value}, allowed {min} to {max}");
    }
}
