using System.Buffers.Binary;
using System.IO.Compression;

namespace Kosmos;

/// <summary>
/// Dokładny grunt wokół kosmodromu z pliku <c>sites/*.plan</c>: brzegi,
/// drogi i lasy, których nie ma na mapie całego ciała. Rysuje go
/// narzedzia/canaveral.py, a pokazuje siteplan.glsl.
/// </summary>
/// <remarks>
/// Kwadrat o boku 52 km z północą u góry. Cztery bajty na punkt: barwa sRGB
/// i grunt, gdzie 0 to woda, 128 goły ląd, a 255 las.
/// Shader wygasza plan po promieniu od platformy. Pomniejszenia obejmują
/// cały kwadrat, żeby jego brzegi nie rozmywały się przed próbkowaniem.
/// </remarks>
public sealed class SitePlan
{
    /// <summary>Punktów na bok.</summary>
    public const int Side = 2048;

    /// <summary>Ile pomniejszeń, licząc pełny rozmiar.</summary>
    public const int Levels = 12;

    /// <summary>Najwięcej planów naraz, bo każdy zajmuje 22 MB karty.
    /// </summary>
    public const int Most = 4;

    const int HeaderSize = 7, Channels = 4;

    readonly string path;

    /// <summary>Sprawdza nagłówek pliku.</summary>
    /// <exception cref="InvalidDataException">To nie plan.</exception>
    public SitePlan(string path)
    {
        this.path = path;
        using FileStream file = File.OpenRead(path);
        Span<byte> header = stackalloc byte[HeaderSize];
        if (file.ReadAtLeast(header, HeaderSize, false) < HeaderSize
            || !header.StartsWith("FPLN"u8)
            || header[4] != 1
            || BinaryPrimitives.ReadUInt16LittleEndian(header[5..]) != Side)
            throw new InvalidDataException(
                $"sites/{Path.GetFileName(path)}: this is not a plan");
    }

    /// <summary>Czyta plan i dokłada kolejne pomniejszenia, każde o połowę
    /// mniejsze.</summary>
    /// <exception cref="InvalidDataException">Plik jest zepsuty.
    /// </exception>
    public byte[] Read()
    {
        using FileStream file = File.OpenRead(path);
        file.Position = HeaderSize;
        using var unpacked = new ZLibStream(
            file, CompressionMode.Decompress);
        var plane = new byte[Side * Side];
        var level = new byte[Side * Side * Channels];
        try
        {
            for (int channel = 0; channel < Channels; channel++)
            {
                unpacked.ReadExactly(plane);
                Unfold(plane, level, channel);
            }
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException(
                $"sites/{Path.GetFileName(path)}: truncated file");
        }
        return WithSmaller(level);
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

    static byte[] WithSmaller(byte[] level)
    {
        var all = new List<byte>(level.Length * 4 / 3 + Channels);
        all.AddRange(level);
        for (int side = Side; side > 1; side /= 2)
            all.AddRange(level = Halved(level, side));
        return [.. all];
    }

    static byte[] Halved(byte[] level, int side)
    {
        int half = side / 2, row = side * Channels;
        var result = new byte[half * half * Channels];
        for (int i = 0; i < result.Length; i++)
        {
            int channel = i % Channels, point = i / Channels;
            int from = point / half * 2 * row
                + point % half * 2 * Channels + channel;
            result[i] = (byte)((level[from] + level[from + Channels]
                + level[from + row] + level[from + row + Channels] + 2) / 4);
        }
        return result;
    }
}
