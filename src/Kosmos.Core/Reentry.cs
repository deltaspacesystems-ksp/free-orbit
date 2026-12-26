using System.Numerics;
using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Rozżarzone powietrze wokół statku, do narysowania.</summary>
/// <param name="AirFlow">
/// Dokąd powietrze opływa statek, w jego układzie; długość 1.
/// </param>
/// <param name="Plasma">Jasność, 0 = zwykłe powietrze.</param>
/// <param name="ThinAir">
/// 0 = gęsta plazma, pomarańczowa; 1 = rzadka, różowo-fioletowa.
/// </param>
/// <param name="Skin">Temperatura poszycia, K.</param>
readonly record struct Reentry(
    Vector3 AirFlow, float Plasma, float ThinAir, float Skin)
{
    // Od tej prędkości (m/s) powietrze za falą uderzeniową zaczyna świecić,
    // a od drugiej świeci w pełni.
    const double Glows = 1900, GlowsFully = 4500;
    const double BrightFlux = 3.5e5;            // W/m²
    const double Dense = 1e-3, Thin = 2e-5;     // kg/m³

    /// <summary>Opisuje powietrze wokół statku.</summary>
    /// <param name="craft">Statek.</param>
    /// <param name="rotation">Obrót, w którym statek jest rysowany.</param>
    /// <param name="crashAge">Sekundy od zniszczenia; szczątki gasną.</param>
    public static Reentry From(
        Craft craft, Quaternion rotation, float crashAge)
    {
        double speed = craft.AirVelocity.Length;
        double plasma = Strength(craft) * Portable.Exp(-1.5 * crashAge);
        double thin = Portable.Log(Dense / Math.Max(craft.AirDensity, 1e-12))
            / Portable.Log(Dense / Thin);
        Vector3D flow = speed > 1 ? -craft.AirVelocity.Unit : -craft.Nose;
        return new(
            Turning.RotateBack(rotation, flow).ToSingle(),
            plasma > 0.01 ? (float)plasma : 0,
            (float)Math.Clamp(thin, 0, 1),
            (float)craft.SkinTemperature);
    }

    // Jasność plazmy wokół statku, 0..2.
    static double Strength(Craft craft)
    {
        double hot = Math.Clamp(
            (craft.AirVelocity.Length - Glows) / (GlowsFully - Glows), 0, 1);
        return hot * Math.Sqrt(
            Math.Clamp(craft.HeatFlux / BrightFlux, 0, 4));
    }
}
