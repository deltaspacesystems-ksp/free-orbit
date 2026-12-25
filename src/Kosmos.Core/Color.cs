using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kosmos;

/// <summary>
/// Kolor zapisany w plikach jako "#RRGGBB" (sRGB), a w pamięci liniowy, bo
/// tylko taki można dodawać i mnożyć przez światło.
/// </summary>
[JsonConverter(typeof(Converter))]
public readonly record struct Color(Vector3 Linear)
{
    internal sealed class Converter : JsonConverter<Color>
    {
        public override Color Read(
            ref Utf8JsonReader reader,
            Type type,
            JsonSerializerOptions options)
        {
            string? text = reader.TokenType == JsonTokenType.String
                ? reader.GetString()
                : null;
            if (text is not ['#', _, _, _, _, _, _] || !uint.TryParse(
                text.AsSpan(1), NumberStyles.AllowHexSpecifier, null,
                out uint rgb))
                throw new JsonException("kolor musi mieć postać \"#RRGGBB\"");
            return new(
                new(ToLinear(rgb >> 16), ToLinear(rgb >> 8), ToLinear(rgb)));
        }

        public override void Write(
            Utf8JsonWriter writer,
            Color value,
            JsonSerializerOptions options) =>
            throw new NotSupportedException();

        // Krzywa sRGB dla najniższych 8 bitów.
        static float ToLinear(uint channel)
        {
            float srgb = (channel & 255) / 255f;
            return srgb <= 0.04045f
                ? srgb / 12.92f
                : MathF.Pow((srgb + 0.055f) / 1.055f, 2.4f);
        }
    }
}
