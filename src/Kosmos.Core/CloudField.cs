using System.Buffers.Binary;
using System.IO.Compression;

namespace Kosmos;

/// <summary>
/// Kształty chmur z pliku <c>sky/*.clouds</c>: wyhodowane w symulacji
/// powietrza przez narzedzia/cumulus.py. Kwadrat pola powtarza się
/// w poziomie; czyta go cloudfield.glsl.
/// </summary>
/// <remarks>
/// Cztery bajty na punkt: odległość od brzegu chmury i światło nieba
/// w polu małych cumulusów, a potem to samo w polu dużych.
/// </remarks>
public sealed class CloudField
{
    /// <summary>Punktów w poziomie.</summary>
    public const int Side = 256;

    /// <summary>Punktów w pionie.</summary>
    public const int High = 96;

    const int HeaderSize = 9, Channels = 4;
    const int Points = Side * Side * High;

    readonly string path;

    /// <summary>Sprawdza nagłówek pliku.</summary>
    /// <exception cref="InvalidDataException">To nie to pole.</exception>
    public CloudField(string path)
    {
        this.path = path;
        using FileStream file = File.OpenRead(path);
        Span<byte> header = stackalloc byte[HeaderSize];
        if (file.ReadAtLeast(header, HeaderSize, false) < HeaderSize
            || !header.StartsWith("FCLD"u8)
            || header[4] != 1
            || BinaryPrimitives.ReadUInt16LittleEndian(header[5..]) != Side
            || BinaryPrimitives.ReadUInt16LittleEndian(header[7..]) != High)
            throw new InvalidDataException(
                $"sky/{Path.GetFileName(path)}: these are not clouds");
    }

    /// <summary>Czyta pole, gotowe dla karty.</summary>
    /// <exception cref="InvalidDataException">Plik jest zepsuty.
    /// </exception>
    public byte[] Read()
    {
        using FileStream file = File.OpenRead(path);
        file.Position = HeaderSize;
        using var unpacked = new ZLibStream(
            file, CompressionMode.Decompress);
        var plane = new byte[Points];
        var texels = new byte[Points * Channels];
        try
        {
            for (int channel = 0; channel < Channels; channel++)
            {
                unpacked.ReadExactly(plane);
                Unfold(plane, texels, channel);
            }
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException(
                $"sky/{Path.GetFileName(path)}: truncated file");
        }
        return texels;
    }

    // W pliku jest różnica od sąsiada z lewej, bo tak pakuje się ciaśniej.
    static void Unfold(byte[] plane, byte[] texels, int channel)
    {
        byte value = 0;
        for (int i = 0; i < plane.Length; i++)
        {
            if (i % Side == 0) value = 0;
            value += plane[i];
            texels[Channels * i + channel] = value;
        }
    }

    /// <summary>Czyste niebo dla układu bez pliku z chmurami.</summary>
    public static byte[] Empty() => new byte[Points * Channels];
}
