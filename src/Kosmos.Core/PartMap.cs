using System.IO.Compression;
using System.Security.Cryptography;

namespace Kosmos;

// Spis poziomów mapy części z narzedzia/modele/kpbr.py.
// Każdy odczyt ma własny strumień. W pamięci zostaje tylko spis.
sealed class PartMap
{
    const int Header = 12, Digest = 32, MaxSide = 1024;
    readonly string path;
    readonly float step;
    readonly Level[] levels;

    readonly record struct Level(
        int Width, int Height, int Offset, int Size, byte[] Hash);

    PartMap(string path)
    {
        this.path = path;
        using var file = File.OpenRead(path);
        using var input = new BinaryReader(file);
        if (!input.ReadBytes(4).AsSpan().SequenceEqual("KPB1"u8))
            throw new InvalidDataException();

        int width = input.ReadUInt16(), height = input.ReadUInt16();
        step = input.ReadSingle();
        if (!ValidSide(width) || !ValidSide(height)
            || step is not (>= 1e-7f and <= 100))
            throw new InvalidDataException();

        levels = new Level[1 + int.Log2(Math.Max(width, height))];
        int offset = Header + levels.Length * (4 + Digest);
        for (int i = 0; i < levels.Length; i++)
        {
            int size = input.ReadInt32();
            byte[] hash = input.ReadBytes(Digest);
            int raw = 8 * width * height;
            // Zapas na nagłówki nieskompresowanych bloków deflate.
            if (size < 8 || size > raw + raw / 1000 + 32
                || hash.Length != Digest)
                throw new InvalidDataException();
            levels[i] = new(width, height, offset, size, hash);
            offset += size;
            width = Math.Max(width / 2, 1);
            height = Math.Max(height / 2, 1);
        }
        if (offset != file.Length) throw new InvalidDataException();
    }

    static bool ValidSide(int side) => int.IsPow2(side) && side <= MaxSide;

    /// <summary>Brak mapy lub zły spis zostawia kolory siatki.</summary>
    public static PartMap? Open(string path)
    {
        try
        {
            return new(path);
        }
        catch (Exception e) when (Unavailable(e))
        {
            return null;
        }
    }

    static bool Unavailable(Exception e) =>
        e is IOException or InvalidDataException or UnauthorizedAccessException;

    /// <summary>
    /// Najgrubszy poziom, którego teksel mieści się w pikselu.
    /// Pixel w metrach, scale to powiększenie modelu. Poziom 0 jest pełny.
    /// </summary>
    public int LevelFor(float pixel, float scale)
    {
        float texel = step * scale;
        int level = 0;
        while (level + 1 < levels.Length && 2 * texel <= pixel)
        {
            texel *= 2;
            level++;
        }
        return level;
    }

    internal int Count => levels.Length;

    /// <summary>Rozmiar każdej z dwóch płaszczyzn RGBA8 w tekselach.</summary>
    public (int Width, int Height) Size(int level) =>
        (levels[level].Width, levels[level].Height);

    /// <summary>
    /// Czyta wyłącznie żądany poziom do bufora odbiorcy, po 8 B na teksel.
    /// Najpierw pierwiastek z RGB i metaliczność, potem XY normalnej
    /// (0..255 oznacza -1..1), szorstkość i dostęp nieba.
    /// Po błędzie pominąć zawartość bufora i użyć barw siatki.
    /// </summary>
    public bool TryRead(int level, Span<byte> target)
    {
        Level info = levels[level];
        if (target.Length != 8 * info.Width * info.Height) return false;
        try
        {
            using var file = File.OpenRead(path);
            file.Position = info.Offset;
            using var hash =
                IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var source = new Block(file, info.Size, hash);
            using var zip = new ZLibStream(source, CompressionMode.Decompress);
            zip.ReadExactly(target);
            if (zip.ReadByte() != -1 || source.Position != info.Size
                || !hash.GetHashAndReset().AsSpan().SequenceEqual(info.Hash))
                return false;
            RestoreRows(target, info.Width * 4);
            return true;
        }
        catch (Exception e) when (Unavailable(e))
        {
            return false;
        }
    }

    // ZLibStream czyta z wyprzedzeniem. Ograniczamy go do jednego poziomu
    // i liczymy skrót w locie, bez drugiej kopii tekstury w pamięci.
    sealed class Block(Stream file, int size, IncrementalHash hash) : Stream
    {
        int used;

        public override int Read(Span<byte> buffer)
        {
            int limit = Math.Min(buffer.Length, size - used);
            int count = file.Read(buffer[..limit]);
            hash.AppendData(buffer[..count]);
            used += count;
            return count;
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            Read(buffer.AsSpan(offset, count));

        public override long Position
        {
            get => used;
            set => throw new NotSupportedException();
        }

        public override long Length => size;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();
        public override void SetLength(long value) =>
            throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }

    static void RestoreRows(Span<byte> data, int stride)
    {
        for (int row = 0; row < data.Length; row += stride)
            for (int i = row + 4; i < row + stride; i++)
                data[i] = unchecked((byte)(data[i] + data[i - 4]));
    }
}
