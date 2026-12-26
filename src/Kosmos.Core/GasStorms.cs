using System.Text.Json.Serialization;

namespace Kosmos;

/// <summary>
/// Wiatry i burze planety gazowej: prądy wzdłuż równoleżników, wiry między
/// nimi i chmury z piorunami. Służą tylko do obrazu.
/// </summary>
public sealed record GasStorms
{
    /// <summary>
    /// Wiatr na równiku, m/s; dodatni wieje na wschód. Dalsze prądy są
    /// słabsze i wieją na przemian w obie strony.
    /// </summary>
    public required float Jet { get; init; }

    /// <summary>Jak wyraźne są smugi i zbocza chmur, 0..1.</summary>
    public required float Contrast { get; init; }

    /// <summary>Od tej szerokości biją pioruny, stopnie, 0..90.</summary>
    public float ThunderFrom { get; init; }

    /// <summary>Do tej szerokości, na obu półkulach.</summary>
    public float ThunderTo { get; init; }

    /// <summary>Jaka część wirów w tym pasie to burze, 0..1.</summary>
    public float ThunderShare { get; init; }

    /// <summary>Największa, znana z imienia plama; może jej nie być.</summary>
    public GasSpot? Spot { get; init; }
}

/// <summary>Wielki wir w stałym miejscu.</summary>
public sealed record GasSpot
{
    /// <summary>Szerokość środka, stopnie; północ dodatnia.</summary>
    public required double Latitude { get; init; }

    /// <summary>Długość środka, stopnie; wschód dodatni.</summary>
    public required double Longitude { get; init; }

    /// <summary>Od środka do wschodniego skraju, m.</summary>
    public required float Width { get; init; }

    /// <summary>Od środka do północnego skraju, m.</summary>
    public required float Height { get; init; }

    /// <summary>
    /// Barwa, przez którą mnoży się mapę; biała, gdy plama jest już na niej.
    /// </summary>
    public required Color Tint { get; init; }

    /// <summary>1 = burza z piorunami, 0 = spokojny wir.</summary>
    public float Thunder { get; init; }

    /// <summary>Kierunek od środka ciała, w jego układzie.</summary>
    [JsonIgnore]
    public Vector3D Direction => Body.Toward(Latitude, Longitude);
}
