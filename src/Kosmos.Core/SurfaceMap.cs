using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using static Kosmos.Vector3D;

namespace Kosmos;

/// <summary>Co zawiera mapa. Numery jak w narzedzia/mapy.py.</summary>
public enum MapKind : byte
{
    /// <summary>Kolory gruntu skompresowane BC1, sRGB.</summary>
    Color = 1,

    /// <summary>Wysokości, 16 bitów na punkt.</summary>
    Height = 2,

    /// <summary>Nocne światła miast, 16 bitów na punkt.</summary>
    Lights = 3,
}

/// <summary>Mapy całej powierzchni jednego ciała.</summary>
/// <param name="Color">Kolory.</param>
/// <param name="Height">Wysokości; brak = idealna kula.</param>
/// <param name="Lights">Światła miast; brak = ciemna noc.</param>
public sealed record Surface(
    SurfaceMap Color, SurfaceMap? Height, SurfaceMap? Lights);

/// <summary>
/// Mapa z pliku w <c>maps/</c>, rozłożona na sześć ścian sześcianu
/// w kolejności Vulkana. Dzięki temu nie ściska się przy biegunach, a karta
/// czyta ją samym kierunkiem. Pliki robi narzedzia/mapy.py.
/// </summary>
/// <remarks>
/// Plik to nagłówek (KMAP, wersja, rodzaj, rozmiar, najniższa wartość, krok),
/// a po nim dane zlib. Kolory mają wszystkie poziomy szczegółów, a liczby
/// tylko najdokładniejszy, zapisany jako różnice między sąsiadami.
/// </remarks>
public sealed class SurfaceMap
{
    /// <summary>Największa krawędź ściany, w punktach.</summary>
    public const int MaxSize = 4096;

    const int Version = 1, Faces = 6;
    const int SmallestBlock = 4;        // punktów na krawędź bloku BC1
    const int BlockBytes = 8;

    readonly byte[] texels;
    readonly double low, step;

    SurfaceMap(MapKind kind, int size, float low, float step, byte[] texels)
    {
        (Kind, Size, this.low, this.step) = (kind, size, low, step);
        this.texels = texels;
        if (kind != MapKind.Height) return;
        int least = ushort.MaxValue, most = 0;
        foreach (ushort height in Heights[..(Faces * size * size)])
        {
            least = Math.Min(least, height);
            most = Math.Max(most, height);
        }
        Lowest = low + least * (double)step;
        Highest = low + most * (double)step;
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

    /// <summary>
    /// Punkty dla karty: poziomy od najdokładniejszego, w każdym sześć ścian.
    /// </summary>
    public ReadOnlySpan<byte> Texels => texels;

    /// <summary>Skrót pliku; ten sam plik daje ten sam tekst.</summary>
    public string Hash { get; private init; } = "";

    /// <summary>Liczba poziomów szczegółów.</summary>
    public int Levels => LevelsOf(Kind, Size);

    /// <summary>Rozmiar jednej ściany na danym poziomie, bajty.</summary>
    public int FaceBytes(int level) => FaceBytes(Kind, Size >> level);

    ReadOnlySpan<ushort> Heights =>
        MemoryMarshal.Cast<byte, ushort>(texels);

    static int FaceBytes(MapKind kind, int size) => kind switch
    {
        MapKind.Color => size * size / 16 * BlockBytes,
        _             => size * size * sizeof(ushort),
    };

    // Najmniejsza ściana to jeden blok kompresji.
    static int LevelsOf(MapKind kind, int size) =>
        int.Log2(size) + 1
        - (kind == MapKind.Color ? int.Log2(SmallestBlock) : 0);

    /// <summary>Wczytuje i sprawdza plik.</summary>
    /// <exception cref="InvalidDataException">
    /// To nie jest mapa albo jest uszkodzona.
    /// </exception>
    public static SurfaceMap Load(string path)
    {
        string name = $"maps/{Path.GetFileName(path)}";
        byte[] file = File.ReadAllBytes(path);
        try
        {
            return Read(file);
        }
        catch (Exception e) when (e is EndOfStreamException
            or InvalidDataException)
        {
            throw new InvalidDataException($"{name}: {e.Message}", e);
        }
    }

    static SurfaceMap Read(byte[] file)
    {
        var stream = new MemoryStream(file);
        var header = new BinaryReader(stream);
        if (!header.ReadBytes(4).AsSpan().SequenceEqual("KMAP"u8))
            throw new InvalidDataException("to nie jest mapa tej gry");
        if (header.ReadByte() != Version)
            throw new InvalidDataException("mapa z innej wersji gry");
        var kind = (MapKind)header.ReadByte();
        int size = header.ReadUInt16();
        float low = header.ReadSingle(), step = header.ReadSingle();
        bool sensible = Enum.IsDefined(kind)
            && int.IsPow2(size) && size is >= 8 and <= MaxSize
            && Math.Abs(low) < 1e6 && step is > 0 and < 1000;
        if (!sensible)
            throw new InvalidDataException("nagłówek mapy ma złe wartości");

        int total = Enumerable
            .Range(0, LevelsOf(kind, size))
            .Sum(level => Faces * FaceBytes(kind, size >> level));
        var texels = new byte[total];
        using var data = new ZLibStream(stream, CompressionMode.Decompress);
        if (kind == MapKind.Color) data.ReadExactly(texels);
        else ReadNumbers(
            data,
            size,
            MemoryMarshal.Cast<byte, ushort>(texels.AsSpan()));
        return new(kind, size, low, step, texels)
        {
            Hash = Convert.ToHexString(SHA256.HashData(file)),
        };
    }

    static void ReadNumbers(Stream data, int size, Span<ushort> numbers)
    {
        int count = size * size;
        var packed = new byte[count * sizeof(ushort)];
        for (int face = 0; face < Faces; face++)
        {
            data.ReadExactly(packed);
            Unpack(packed, numbers.Slice(face * count, count), size);
        }
        AddLevels(numbers, size);
    }

    // Najpierw młodsze bajty wszystkich liczb, potem starsze: tak się lepiej
    // kompresują. Znak różnicy siedzi w najniższym bicie. Suma różnic wzdłuż
    // wiersza to zmiana względem wiersza wyżej.
    static void Unpack(byte[] packed, Span<ushort> target, int size)
    {
        int count = target.Length, change = 0;
        for (int i = 0; i < count; i++)
        {
            if (i % size == 0) change = 0;
            int folded = packed[i] | packed[count + i] << 8;
            change += (folded >> 1) ^ -(folded & 1);
            int above = i >= size ? target[i - size] : 0;
            target[i] = (ushort)(above + change);
        }
    }

    // Kolejne poziomy to średnie z kwadratów 2 x 2.
    static void AddLevels(Span<ushort> all, int size)
    {
        while (size > 1)
        {
            int count = Faces * size * size, half = size / 2;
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
        var (face, s, t) = OnCube(direction);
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
                OnCube(FromCube(face, Center(column), Center(row)));
            column = Math.Clamp((int)((s + 1) / 2 * Size), 0, Size - 1);
            row    = Math.Clamp((int)((t + 1) / 2 * Size), 0, Size - 1);
        }
        return Heights[(face * Size + row) * Size + column];
    }

    // Środek punktu w skali -1..1; punkt spoza ściany leży tuż za krawędzią.
    double Center(int index)
    {
        const double justOutside = 1 + 1e-9;
        return Math.Clamp(
            (2 * index + 1.0) / Size - 1, -justOutside, justOutside);
    }

    // Ściana i miejsce na niej w skali -1..1, według specyfikacji Vulkana.
    static (int Face, double S, double T) OnCube(Vector3D v)
    {
        double x = Math.Abs(v.X), y = Math.Abs(v.Y), z = Math.Abs(v.Z);
        if (x >= y && x >= z)
            return v.X > 0
                ? (0, -v.Z / x, -v.Y / x)
                : (1, v.Z / x, -v.Y / x);
        if (y >= z)
            return v.Y > 0
                ? (2, v.X / y, v.Z / y)
                : (3, v.X / y, -v.Z / y);
        return v.Z > 0
            ? (4, v.X / z, -v.Y / z)
            : (5, -v.X / z, -v.Y / z);
    }

    static Vector3D FromCube(int face, double s, double t) => face switch
    {
        0 => new(1, -t, -s),
        1 => new(-1, -t, s),
        2 => new(s, 1, t),
        3 => new(s, -1, -t),
        4 => new(s, -t, 1),
        _ => new(-s, -t, -1),
    };
}
