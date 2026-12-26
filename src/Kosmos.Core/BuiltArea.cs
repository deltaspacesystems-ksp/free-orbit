using System.Runtime.CompilerServices;

namespace Kosmos;

/// <summary>
/// Mapa zabudowy kosmodromu: kwadrat 64 x 64 kratek wokół platformy. Mówi
/// drzewom i głazom, gdzie nie rosnąć, a trawie, gdzie jest skoszona.
/// </summary>
/// <remarks>Bity jak <c>builtUp</c> w common.glsl.</remarks>
sealed class BuiltArea
{
    /// <summary>Kratki na bok.</summary>
    public const int Side = 64;

    /// <summary>Kolejne wiersze od południa, po dwie liczby.</summary>
    [InlineArray(2 * Side)]
    public struct Rows
    {
        uint first;
    }

    // Tyle wolnego zostaje wokół ścian, m.
    const double Margin = 5;

    readonly Vector3D pad, east, north;

    /// <param name="body">Ciało.</param>
    /// <param name="spot">Miejsce startu.</param>
    /// <param name="buildings">Budynki na gruncie.</param>
    /// <param name="models">Modele, dla ich rozmiarów.</param>
    public BuiltArea(
        Body body, LaunchSite spot, StandingBuilding[] buildings,
        IReadOnlyDictionary<string, Model> models)
    {
        Vector3D q = spot.Direction;
        pad = q * (body.Radius + body.LevelOf(spot));
        east = Vector3D.Cross(new(0, 0, -1), q).Unit;
        north = Vector3D.Cross(q, east);
        Half = 100 + buildings
            .Select(building => (building.Place - pad).Length)
            .DefaultIfEmpty(0).Max();
        foreach (StandingBuilding building in buildings)
            Mark(building, models[building.Model]);
    }

    /// <summary>Połowa boku kwadratu, m.</summary>
    public double Half { get; }

    /// <summary>Bity kratek.</summary>
    public Rows Cells;

    /// <summary>Czy w tym miejscu coś stoi.</summary>
    /// <param name="place">Miejsce w układzie ciała, m.</param>
    public bool Covers(Vector3D place)
    {
        var (column, row) = CellOf(place - pad);
        return column is >= 0 and < Side && row is >= 0 and < Side
            && (Cells[2 * row + column / 32] >> (column % 32) & 1) != 0;
    }

    (int Column, int Row) CellOf(Vector3D off)
    {
        double scale = Side / (2 * Half);
        return (
            (int)Math.Floor((Vector3D.Dot(off, east) + Half) * scale),
            (int)Math.Floor((Vector3D.Dot(off, north) + Half) * scale));
    }

    void Mark(StandingBuilding building, Model model)
    {
        Vector3D across = Vector3D.Cross(building.Along, building.Up);
        double step = Half / Side;
        double Least(float low) => low * building.Scale - Margin;
        double Most(float high) => high * building.Scale + Margin;
        for (double x = Least(model.Low.X);
            x < Most(model.High.X) + step; x += step)
        for (double z = Least(model.Low.Z);
            z < Most(model.High.Z) + step; z += step)
        {
            var (column, row) = CellOf(
                building.Place - pad
                + building.Along * Math.Min(x, Most(model.High.X))
                + across * Math.Min(z, Most(model.High.Z)));
            if (column is >= 0 and < Side && row is >= 0 and < Side)
                Cells[2 * row + column / 32] |= 1u << (column % 32);
        }
    }
}
