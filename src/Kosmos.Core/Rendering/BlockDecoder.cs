using System.Buffers.Binary;

namespace Kosmos.Rendering;

/// <summary>
/// Rozpakowuje bloki BC1 i BC3 na zwykłe piksele RGBA, dla kart, które tych
/// formatów nie znają, jak w większości iPhone'ów.
/// </summary>
static class BlockDecoder
{
    const int Side = 4;                 // pikseli na krawędź bloku
    const int ColorBytes = 8;           // BC1, a w BC3 druga połowa

    /// <summary>Rozpakowuje jeden kwadratowy obraz.</summary>
    /// <param name="blocks">Bloki, wiersz po wierszu.</param>
    /// <param name="hasAlpha">Czy to BC3, a nie BC1.</param>
    /// <param name="size">Krawędź w pikselach, wielokrotność 4.</param>
    /// <param name="target">Miejsce na size x size x 4 bajty.</param>
    public static void Decode(
        ReadOnlySpan<byte> blocks, bool hasAlpha, int size,
        Span<byte> target)
    {
        int bytes = hasAlpha ? 2 * ColorBytes : ColorBytes;
        Span<byte> pixels = stackalloc byte[Side * Side * 4];
        int across = size / Side;
        for (int number = 0; number < across * across; number++)
        {
            ReadOnlySpan<byte> block = blocks.Slice(number * bytes, bytes);
            DecodeColor(block[^ColorBytes..], hasAlpha, pixels);
            if (hasAlpha) DecodeAlpha(block, pixels);
            int corner = (number / across * size + number % across) * Side;
            for (int row = 0; row < Side; row++)
                pixels.Slice(row * Side * 4, Side * 4)
                    .CopyTo(target[((corner + row * size) * 4)..]);
        }
    }

    static void DecodeColor(
        ReadOnlySpan<byte> block, bool alwaysFour, Span<byte> pixels)
    {
        ushort first = BinaryPrimitives.ReadUInt16LittleEndian(block);
        ushort second = BinaryPrimitives.ReadUInt16LittleEndian(block[2..]);
        uint pattern = BinaryPrimitives.ReadUInt32LittleEndian(block[4..]);
        bool four = alwaysFour || first > second;
        Span<byte> colors = stackalloc byte[16];
        Unpack(first, colors);
        Unpack(second, colors[4..]);
        for (int i = 0; i < 3; i++)
        {
            int a = colors[i], b = colors[4 + i];
            colors[8 + i] = (byte)(four ? (2 * a + b) / 3 : (a + b) / 2);
            colors[12 + i] = (byte)(four ? (a + 2 * b) / 3 : 0);
        }
        colors[11] = colors[15] = 255;
        for (int i = 0; i < Side * Side; i++)
            colors.Slice((int)(pattern >> 2 * i & 3) * 4, 4)
                .CopyTo(pixels[(4 * i)..]);
    }

    // 5, 6 i 5 bitów; najstarsze bity powtórzone na końcu dają pełne 255.
    static void Unpack(ushort packed, Span<byte> color)
    {
        int red = packed >> 11, green = packed >> 5 & 63, blue = packed & 31;
        color[0] = (byte)(red << 3 | red >> 2);
        color[1] = (byte)(green << 2 | green >> 4);
        color[2] = (byte)(blue << 3 | blue >> 2);
        color[3] = 255;
    }

    static void DecodeAlpha(ReadOnlySpan<byte> block, Span<byte> pixels)
    {
        int first = block[0], second = block[1];
        ulong pattern = BinaryPrimitives.ReadUInt64LittleEndian(block) >> 16;
        for (int i = 0; i < Side * Side; i++)
        {
            int choice = (int)(pattern >> 3 * i & 7);
            pixels[4 * i + 3] = (byte)(choice switch
            {
                0 => first,
                1 => second,
                _ when first > second =>
                    ((8 - choice) * first + (choice - 1) * second) / 7,
                6 => 0,
                7 => 255,
                _ => ((6 - choice) * first + (choice - 1) * second) / 5,
            });
        }
    }
}
