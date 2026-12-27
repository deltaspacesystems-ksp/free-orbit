using System.Buffers.Binary;
using System.IO.Compression;

namespace Kosmos;

/// <summary>
/// Niebo tła z pliku <c>sky/*.sky</c>: spis gwiazd i obraz Drogi Mlecznej.
/// Plik robi narzedzia/niebo.py; tam jest opis układu bajtów.
/// </summary>
/// <remarks>
/// Kierunek w świecie trafia na kwadrat rzutem ośmiościennym, tak samo jak
/// w stars.glsl. Gwiazda leży w każdej komórce, do której sięga jej blask,
/// więc karta sprawdza tylko jedną.
/// </remarks>
public sealed class StarMap
{
    /// <summary>Bok siatki gwiazd, jak STAR_CELLS w stars.glsl.</summary>
    public const int Cells = 512;

    /// <summary>Ile gwiazd mieści komórka, jak STAR_LAYERS.</summary>
    public const int Layers = 3;

    /// <summary>Bok obrazu Drogi Mlecznej.</summary>
    public const int ImageSize = 2048;

    const int HeaderSize = 10;
    const int StarBytes = Layers * Cells * Cells * 8;
    const int ImageBytes = ImageSize * ImageSize * 4;

    readonly string path;

    /// <summary>Sprawdza nagłówek pliku.</summary>
    /// <exception cref="InvalidDataException">To nie to niebo.</exception>
    public StarMap(string path)
    {
        this.path = path;
        using FileStream file = File.OpenRead(path);
        Span<byte> header = stackalloc byte[HeaderSize];
        if (file.ReadAtLeast(header, HeaderSize, false) < HeaderSize
            || !header.StartsWith("FSKY"u8)
            || header[4] != 1
            || BinaryPrimitives.ReadUInt16LittleEndian(header[5..]) != Cells
            || header[7] != Layers
            || BinaryPrimitives.ReadUInt16LittleEndian(header[8..])
                != ImageSize)
            throw new InvalidDataException(
                $"sky/{Path.GetFileName(path)}: this is not a sky map");
    }

    /// <summary>Czyta gwiazdy i obraz, gotowe dla karty.</summary>
    /// <returns>
    /// Gwiazdy po cztery liczby 16-bitowe i obraz po cztery bajty.
    /// </returns>
    /// <exception cref="InvalidDataException">Plik jest ucięty.</exception>
    public (byte[] Stars, byte[] Image) Read()
    {
        using FileStream file = File.OpenRead(path);
        file.Position = HeaderSize;
        using var unpacked = new BrotliStream(
            file, CompressionMode.Decompress);
        byte[] stars = new byte[StarBytes], image = new byte[ImageBytes];
        try
        {
            unpacked.ReadExactly(stars);
            unpacked.ReadExactly(image);
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException(
                $"sky/{Path.GetFileName(path)}: truncated file");
        }
        return (stars, image);
    }

    /// <summary>Puste niebo dla układu bez mapy.</summary>
    public static (byte[] Stars, byte[] Image) Empty() =>
        (new byte[StarBytes], new byte[ImageBytes]);
}
