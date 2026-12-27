using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Kosmos;

/// <summary>
/// Co zawiera mapa. Numery jak w narzedzia/kmap.py.
/// </summary>
public enum MapKind : byte
{
    /// <summary>Kolory gruntu skompresowane BC1, sRGB.</summary>
    Color = 1,

    /// <summary>Wysokości, 16 bitów na punkt.</summary>
    Height = 2,

    /// <summary>Nocne światła miast, 16 bitów na punkt.</summary>
    Lights = 3,

    /// <summary>
    /// Pogoda skompresowana BC3: w barwach wysokość kłębów, udział warstw
    /// i wysokie chmury, a w przezroczystości pokrycie.
    /// </summary>
    Clouds = 4,
}

/// <summary>Mapy całej powierzchni jednego ciała.</summary>
/// <param name="Color">Kolory.</param>
/// <param name="Height">Wysokości; brak = idealna kula.</param>
/// <param name="Lights">Światła miast; brak = ciemna noc.</param>
/// <param name="Clouds">Pogoda; brak = losowa z szumu.</param>
public sealed record Surface(
    SurfaceMap Color,
    SurfaceMap? Height,
    SurfaceMap? Lights,
    SurfaceMap? Clouds);

/// <summary>
/// Mapa z pliku w <c>maps/</c>, rozłożona na <see cref="CubeSides"/>. Plik
/// to osobno spakowane kawałki, więc w pamięci są tylko te, które są akurat
/// potrzebne: karta bierze poziomy szczegółów, a fizyka kafle wysokości.
/// </summary>
/// <remarks>
/// Układ pliku opisuje narzedzia/kmap.py. Zmieniać razem.
/// </remarks>
public sealed class SurfaceMap
{
    /// <summary>Największa krawędź ściany, w punktach.</summary>
    public const int MaxSize = 4096;

    /// <summary>Krawędź ściany w wersji oglądanej z daleka.</summary>
    public const int BaseSize = 256;

    const int Version = 2;
    const int HeaderBytes = 24, HashBytes = 32;
    const int ListedBytes = sizeof(uint) + HashBytes;
    const int TileSize = 512;
    const int SmallestBlock = 4;        // punktów na krawędź bloku

    // Części bloku w bajtach. W pliku leżą osobno, bo tak lepiej się
    // pakują: BC1 to dwa kolory i wzór, a BC3 ma przed nimi jeszcze dwie
    // przezroczystości i ich wzór.
    static readonly int[] colorFields = [4, 4], cloudFields = [2, 6, 4, 4];

    readonly record struct Chunk(long Start, int Length, byte[] Hash);

    // Kafel wysokości dla fizyki.
    sealed class Tile(ushort[] numbers)
    {
        public readonly ushort[] Numbers = numbers;
        public long Used;
    }

    // Kafle wszystkich map razem: 64 to 32 MB.
    const int MaxTiles = 64;
    static readonly Lock loading = new();
    static readonly List<(SurfaceMap Map, int Number)> loaded = [];

    readonly string name;
    readonly Microsoft.Win32.SafeHandles.SafeFileHandle file;
    readonly Chunk[] chunks;
    readonly double low, step;
    readonly Tile?[] tiles = [];

    /// <summary>Otwiera mapę i sprawdza jej spis treści.</summary>
    /// <exception cref="InvalidDataException">
    /// To nie jest mapa albo jest uszkodzona.
    /// </exception>
    public SurfaceMap(string path)
    {
        name = $"maps/{Path.GetFileName(path)}";
        file = File.OpenHandle(path);
        byte[] header = ReadAt(0, HeaderBytes);
        if (!header.AsSpan(0, 4).SequenceEqual("KMAP"u8))
            throw Broken("this is not a map of this game");
        if (header[4] != Version)
            throw Broken("the map is from another version of the game");
        Kind = (MapKind)header[5];
        Size = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(6));
        low  = BinaryPrimitives.ReadSingleLittleEndian(header.AsSpan(8));
        step = BinaryPrimitives.ReadSingleLittleEndian(header.AsSpan(12));
        int least = BinaryPrimitives.ReadUInt16LittleEndian(
            header.AsSpan(16));
        int most = BinaryPrimitives.ReadUInt16LittleEndian(
            header.AsSpan(18));
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(
            header.AsSpan(20));
        bool sensible = Enum.IsDefined(Kind)
            && int.IsPow2(Size) && Size is >= 8 and <= MaxSize
            && Math.Abs(low) < 1e6 && step is > 0 and < 1000
            && least <= most && count == ExpectedChunks;
        if (!sensible) throw Broken("the map header has bad values");

        (Lowest, Highest) = (low + least * step, low + most * step);
        byte[] list = ReadAt(HeaderBytes, (int)count * ListedBytes);
        chunks = ReadList(list);
        Hash = Convert.ToHexString(SHA256.HashData([.. header, .. list]));
        if (Fields == null) tiles = new Tile?[TilesPerFace * CubeSides.Count];
        if (Kind == MapKind.Color) Average = ReadAverage();
    }

    /// <summary>Co zawiera.</summary>
    public MapKind Kind { get; }

    /// <summary>Krawędź ściany w punktach, potęga dwójki.</summary>
    public int Size { get; }

    /// <summary>Najniższe miejsce, m.</summary>
    public double Lowest { get; }

    /// <summary>Najwyższe miejsce, m.</summary>
    public double Highest { get; }

    /// <summary>Wysokość w metrach dla wartości 0 na karcie.</summary>
    public float Low => (float)low;

    /// <summary>O ile metrów wyżej jest wartość 1 na karcie.</summary>
    public float Range => (float)(step * ushort.MaxValue);

    /// <summary>Średni kolor, liniowy RGB; tylko dla kolorów.</summary>
    public Vector3 Average { get; }

    /// <summary>
    /// Skrót spisu treści, a w nim są skróty wszystkich kawałków: ta sama
    /// mapa daje ten sam tekst.
    /// </summary>
    public string Hash { get; }

    // Null oznacza mapę liczb.
    int[]? Fields => Kind switch
    {
        MapKind.Color  => colorFields,
        MapKind.Clouds => cloudFields,
        _              => null,
    };

    int TileSide => Math.Min(TileSize, Size);

    int TilesAcross => Size / TileSide;

    int TilesPerFace => TilesAcross * TilesAcross;

    int ExpectedChunks => Fields != null
        ? LevelsFrom(Size) * CubeSides.Count
        : (TilesPerFace + (Size > BaseSize ? 1 : 0)) * CubeSides.Count;

    /// <summary>
    /// Najmniejszy dostępny rozmiar ściany nie mniejszy niż podany.
    /// </summary>
    /// <param name="wanted">Ile punktów by się przydało.</param>
    /// <remarks>
    /// Rozmiary rosną co cztery razy, żeby przy zbliżaniu nie wczytywać
    /// mapy na każdym kroku.
    /// </remarks>
    public int SizeFor(double wanted)
    {
        int size = Math.Min(BaseSize, Size);
        while (size < wanted && size < Size) size = Math.Min(size * 4, Size);
        return size;
    }

    /// <summary>
    /// Liczba poziomów od ściany podanego rozmiaru w dół. Najmniejsza
    /// ściana obrazu to jeden blok kompresji.
    /// </summary>
    public int LevelsFrom(int size) => int.Log2(size) + 1
        - (Fields != null ? int.Log2(SmallestBlock) : 0);

    /// <summary>Rozmiar jednej ściany o podanej krawędzi, bajty.</summary>
    public int FaceBytes(int size) => Fields is { } fields
        ? size * size / 16 * fields.Sum()
        : size * size * sizeof(ushort);

    /// <summary>Rozmiar wszystkich poziomów od podanego, bajty.</summary>
    public int BytesFrom(int size) => Enumerable
        .Range(0, LevelsFrom(size))
        .Sum(level => CubeSides.Count * FaceBytes(size >> level));

    InvalidDataException Broken(string reason) => new($"{name}: {reason}");

    byte[] ReadAt(long start, int length)
    {
        var bytes = new byte[length];
        int done = 0;
        while (done < length)
        {
            int read = RandomAccess.Read(
                file, bytes.AsSpan(done), start + done);
            if (read == 0) throw Broken("the file is truncated");
            done += read;
        }
        return bytes;
    }

    Chunk[] ReadList(byte[] list)
    {
        long start = HeaderBytes + list.Length;
        var result = new Chunk[list.Length / ListedBytes];
        for (int i = 0; i < result.Length; i++)
        {
            ReadOnlySpan<byte> entry =
                list.AsSpan(i * ListedBytes, ListedBytes);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(entry);
            // Spakowane nie bywa dużo większe od największego kawałka.
            if (length > 2 * FaceBytes(Size))
                throw Broken("the table of contents has bad values");
            result[i] = new(
                start, (int)length, entry[sizeof(uint)..].ToArray());
            start += length;
        }
        return start == RandomAccess.GetLength(file)
            ? result
            : throw Broken("the file has a wrong length");
    }

    void Unpack(int number, Span<byte> target)
    {
        Chunk chunk = chunks[number];
        byte[] packed = ReadAt(chunk.Start, chunk.Length);
        bool intact =
            SHA256.HashData(packed).AsSpan().SequenceEqual(chunk.Hash)
            && BrotliDecoder.TryDecompress(packed, target, out int written)
            && written == target.Length;
        if (!intact) throw Broken($"chunk {number} is damaged");
    }

    // Średnia końców bloków z ostatniego poziomu, na którym każda ściana
    // to jeden blok.
    Vector3 ReadAverage()
    {
        Vector3 sum = default;
        Span<byte> block = stackalloc byte[8];
        for (int face = 0; face < CubeSides.Count; face++)
        {
            Unpack(chunks.Length - CubeSides.Count + face, block);
            sum += Unpacked(BinaryPrimitives.ReadUInt16LittleEndian(block))
                + Unpacked(
                    BinaryPrimitives.ReadUInt16LittleEndian(block[2..]));
        }
        return sum / (2 * CubeSides.Count);
    }

    // Kolor zapisany na 5, 6 i 5 bitach.
    static Vector3 Unpacked(ushort packed) => Color.FromRgb(
        (uint)((packed >> 11) * 255 / 31 << 16
            | (packed >> 5 & 63) * 255 / 63 << 8
            | (packed & 31) * 255 / 31)).Linear;

    /// <summary>
    /// Rozpakowuje wszystkie poziomy od ściany podanego rozmiaru, na
    /// wszystkich rdzeniach. W każdym poziomie jest sześć ścian.
    /// </summary>
    /// <param name="size">Wynik <see cref="SizeFor"/>.</param>
    /// <param name="target">
    /// Pamięć na <see cref="BytesFrom"/> bajtów; tylko do niej pisze.
    /// </param>
    public void Read(int size, nint target)
    {
        if (Fields is { } fields) ReadBlocks(size, fields, target);
        else ReadNumbers(size, target);
    }

    unsafe void ReadBlocks(int size, int[] fields, nint target)
    {
        int skipped = (LevelsFrom(Size) - LevelsFrom(size)) * CubeSides.Count;
        Parallel.For(skipped, chunks.Length, number =>
        {
            int level = (number - skipped) / CubeSides.Count;
            int face = (number - skipped) % CubeSides.Count;
            int bytes = FaceBytes(size >> level);
            long start = BytesFrom(size) - BytesFrom(size >> level)
                + (long)face * bytes;
            byte[] parts = ArrayPool<byte>.Shared.Rent(bytes);
            Unpack(number, parts.AsSpan(0, bytes));
            Interleave(
                parts, fields, new((byte*)target + start, bytes));
            ArrayPool<byte>.Shared.Return(parts);
        });
    }

    // Składa bloki z części, które w pliku leżą osobno.
    static void Interleave(byte[] parts, int[] fields, Span<byte> target)
    {
        int block = fields.Sum(), count = target.Length / block;
        int from = 0, offset = 0;
        foreach (int field in fields)
        {
            for (int i = 0; i < count; i++, from += field)
                parts.AsSpan(from, field)
                    .CopyTo(target[(i * block + offset)..]);
            offset += field;
        }
    }

    // Pamięć karty wolno czytać tylko bardzo powoli, a średnie potrzebują
    // czytania, więc powstają obok.
    unsafe void ReadNumbers(int size, nint target)
    {
        bool small = size <= BaseSize && Size > BaseSize;
        int from = small ? BaseSize : Size;
        int total = BytesFrom(from);
        var all = (byte*)NativeMemory.Alloc((nuint)total);
        try
        {
            if (small)
                for (int face = 0; face < CubeSides.Count; face++)
                    ReadFace(face, (ushort*)all);
            else
                Parallel.For(0, tiles.Length, number =>
                    PlaceTile(number, (ushort*)all));
            AddLevels(new(all, total / sizeof(ushort)), from);
            int wanted = BytesFrom(size);
            new ReadOnlySpan<byte>(all + total - wanted, wanted)
                .CopyTo(new((byte*)target, wanted));
        }
        finally
        {
            NativeMemory.Free(all);
        }
    }

    unsafe void ReadFace(int face, ushort* all)
    {
        const int count = BaseSize * BaseSize;
        ReadNumbers(tiles.Length + face, BaseSize)
            .CopyTo(new Span<ushort>(all + face * count, count));
    }

    unsafe void PlaceTile(int number, ushort* all)
    {
        ushort[] numbers = ReadNumbers(number, TileSide);
        int face = number / TilesPerFace, inFace = number % TilesPerFace;
        long corner = ((long)face * Size + inFace / TilesAcross * TileSide)
            * Size + inFace % TilesAcross * TileSide;
        for (int row = 0; row < TileSide; row++)
            numbers.AsSpan(row * TileSide, TileSide).CopyTo(
                new(all + corner + (long)row * Size, TileSide));
    }

    // Najpierw młodsze bajty wszystkich liczb, potem starsze: tak się lepiej
    // kompresują. Znak różnicy siedzi w najniższym bicie. Suma różnic wzdłuż
    // wiersza to zmiana względem wiersza wyżej.
    ushort[] ReadNumbers(int chunk, int side)
    {
        int count = side * side, change = 0;
        var numbers = new ushort[count];
        byte[] packed = ArrayPool<byte>.Shared.Rent(2 * count);
        Unpack(chunk, packed.AsSpan(0, 2 * count));
        for (int i = 0; i < count; i++)
        {
            if (i % side == 0) change = 0;
            int folded = packed[i] | packed[count + i] << 8;
            change += (folded >> 1) ^ -(folded & 1);
            int above = i >= side ? numbers[i - side] : 0;
            numbers[i] = (ushort)(above + change);
        }
        ArrayPool<byte>.Shared.Return(packed);
        return numbers;
    }

    // Kolejne poziomy to średnie z kwadratów 2 x 2.
    static void AddLevels(Span<ushort> all, int size)
    {
        while (size > 1)
        {
            int count = CubeSides.Count * size * size, half = size / 2;
            Span<ushort> from = all[..count], to = all[count..];
            for (int i = 0; i < count / 4; i++)
            {
                int corner = CornerOf(i, half);
                to[i] = (ushort)((from[corner] + from[corner + 1]
                    + from[corner + size] + from[corner + size + 1] + 2) / 4);
            }
            all = to;
            size = half;
        }
    }

    // Lewy górny punkt kwadratu, z którego powstaje punkt i o połowę
    // mniejszego poziomu.
    static int CornerOf(int i, int half) =>
        i / half * 4 * half + i % half * 2;

    /// <summary>
    /// Wysokość w metrach w podanym kierunku od środka ciała, w jego
    /// układzie. Między punktami mapy przechodzi liniowo, tak samo jak
    /// w terrain.glsl, żeby rakieta stała na tym gruncie, który widać.
    /// </summary>
    public double HeightAt(Vector3D direction)
    {
        var (face, s, t) = CubeSides.OnCube(direction);
        double x = (s + 1) / 2 * Size - 0.5, y = (t + 1) / 2 * Size - 0.5;
        int column = (int)Math.Floor(x), row = (int)Math.Floor(y);
        double right = x - column, below = y - row;
        double top = TexelAt(face, column, row) * (1 - right)
            + TexelAt(face, column + 1, row) * right;
        double bottom = TexelAt(face, column, row + 1) * (1 - right)
            + TexelAt(face, column + 1, row + 1) * right;
        return low + step * (top * (1 - below) + bottom * below);
    }

    double TexelAt(int face, int column, int row)
    {
        bool aside = (uint)column >= Size, above = (uint)row >= Size;
        if (aside && above)
        {
            // W rogu stykają się tylko trzy punkty, a czwarty to ich
            // średnia, tak samo jak na karcie.
            int insideColumn = Math.Clamp(column, 0, Size - 1);
            int insideRow = Math.Clamp(row, 0, Size - 1);
            return (TexelAt(face, insideColumn, insideRow)
                + TexelAt(face, column, insideRow)
                + TexelAt(face, insideColumn, row)) / 3;
        }
        if (aside || above)
        {
            // Tuż za krawędzią zaczyna się sąsiednia ściana.
            (face, double s, double t) =
                CubeSides.OnCube(CubeSides.FromCube(
                    face, Center(column), Center(row)));
            column = Math.Clamp((int)((s + 1) / 2 * Size), 0, Size - 1);
            row    = Math.Clamp((int)((t + 1) / 2 * Size), 0, Size - 1);
        }
        return NumberAt(face, column, row);
    }

    ushort NumberAt(int face, int column, int row)
    {
        int side = TileSide;
        int number = (face * TilesAcross + row / side) * TilesAcross
            + column / side;
        Tile tile = tiles[number] ?? LoadTile(number);
        tile.Used = Environment.TickCount64;
        return tile.Numbers[row % side * side + column % side];
    }

    // Wiele światów naraz może pytać o ten sam kafel. Zawartość pamięci
    // nie zmienia wyniku, tylko czas.
    Tile LoadTile(int number)
    {
        lock (loading)
        {
            if (tiles[number] is { } ready) return ready;
            if (loaded.Count >= MaxTiles)
            {
                var oldest = loaded.MinBy(t => t.Map.tiles[t.Number]!.Used);
                oldest.Map.tiles[oldest.Number] = null;
                loaded.Remove(oldest);
            }
            var tile = new Tile(ReadNumbers(number, TileSide))
            {
                Used = Environment.TickCount64,
            };
            loaded.Add((this, number));
            return tiles[number] = tile;
        }
    }

    // Środek punktu w skali -1..1; punkt spoza ściany leży tuż za krawędzią.
    double Center(int index)
    {
        const double justOutside = 1 + 1e-9;
        return Math.Clamp(
            (2 * index + 1.0) / Size - 1, -justOutside, justOutside);
    }
}
