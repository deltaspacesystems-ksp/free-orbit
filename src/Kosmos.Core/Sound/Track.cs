using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace Kosmos.Sound;

/// <summary>
/// Utwór z pliku <c>music/*.music</c>, rozpakowywany po kawałku w czasie
/// grania. Układ pliku i sposób kompresji opisuje narzedzia/muzyka.py.
/// </summary>
public sealed class Track
{
    /// <summary>Próbek na sekundę w każdym kanale.</summary>
    public const int Rate = 44100;

    /// <summary>Tyle próbek w kanale daje jedno okno.</summary>
    public const int Hop = 1024;

    const int Version = 1, FixedHeader = 15, Channels = 2;
    const int MostFramesPerChunk = 256, LargestFile = 40_000_000;
    const int LargestHeader = 1024;
    const int StepZero = 60;        // numer kroku równego 1

    // Granice pasm, jak EDGES w muzyka.py.
    static readonly int[] Edges =
    [
        0, 4, 8, 12, 16, 20, 26, 32, 40, 50, 62, 78, 98, 124, 156, 196, 246,
        308, 386, 482, 600, 744, 880,
    ];
    static readonly int Bands = Edges.Length - 1, Lines = Edges[^1];

    static readonly Complex[] Twiddles = [.. Enumerable.Range(0, Hop)
        .Select(i => Complex.FromPolarCoordinates(1, Math.PI * i / Hop))];
    static readonly double[] Window = [.. Enumerable.Range(0, 2 * Hop)
        .Select(i => Math.Sin(Math.PI / (2 * Hop) * (i + 0.5)))];

    readonly string path;
    byte[] file;                // cały tylko wtedy, gdy utwór gra
    readonly int start, frames, perChunk;
    readonly byte[] plain;
    readonly Complex[] wave = new Complex[2 * Hop];
    readonly double[][] tail = [new double[Hop], new double[Hop]];
    int frame, nextChunk;

    /// <summary>Tytuł.</summary>
    public string Title { get; }

    /// <summary>Kto skomponował i nagrał.</summary>
    public string Author { get; }

    /// <summary>Na jakich zasadach wolno używać utworu.</summary>
    public string Licence { get; }

    /// <summary>Długość, s.</summary>
    public double Seconds => (double)frames * Hop / Rate;

    /// <summary>
    /// Czyta sam opis; przed graniem trzeba <see cref="Rewind"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">Plik jest zepsuty.</exception>
    public Track(string path)
    {
        if (new FileInfo(path).Length > LargestFile) throw Broken(path);
        this.path = path;
        using (FileStream opened = File.OpenRead(path))
        {
            file = new byte[Math.Min(opened.Length, LargestHeader)];
            opened.ReadExactly(file);
        }
        ReadOnlySpan<byte> header = file;
        if (header.Length < FixedHeader || !header.StartsWith("FMUS"u8)
            || header[4] != Version
            || BinaryPrimitives.ReadUInt32LittleEndian(header[5..]) != Rate)
            throw Broken(path);
        frames = BinaryPrimitives.ReadInt32LittleEndian(header[9..]);
        perChunk = BinaryPrimitives.ReadUInt16LittleEndian(header[13..]);
        if (frames <= 0 || perChunk is 0 or > MostFramesPerChunk)
            throw Broken(path);
        int at = FixedHeader;
        Title   = ReadText(path, ref at);
        Author  = ReadText(path, ref at);
        Licence = ReadText(path, ref at);
        nextChunk = start = at;
        plain = new byte[Channels * perChunk * (Bands + Lines)];
    }

    static InvalidDataException Broken(string path) =>
        new($"music/{Path.GetFileName(path)}: zepsuty utwór");

    string ReadText(string path, ref int at)
    {
        if (at + 2 > file.Length) throw Broken(path);
        int length =
            BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(at));
        at += 2 + length;
        if (length > 200 || at > file.Length) throw Broken(path);
        return Encoding.UTF8.GetString(file, at - length, length);
    }

    /// <summary>Przygotowuje granie od początku.</summary>
    public void Rewind()
    {
        file = File.ReadAllBytes(path);
        (frame, nextChunk) = (0, start);
        foreach (double[] channel in tail) Array.Clear(channel);
    }

    /// <summary>Zwalnia pamięć po graniu.</summary>
    public void Close() => file = [];

    /// <summary>Rozpakowuje następne okno.</summary>
    /// <param name="samples">
    /// Miejsce na Hop par próbek: lewa, prawa, lewa...
    /// </param>
    /// <returns>False, gdy utwór się skończył albo dalej jest zepsuty.
    /// </returns>
    public bool Read(Span<float> samples)
    {
        int inChunk = frame % perChunk;
        if (frame >= frames || inChunk == 0 && !Unpack()) return false;
        int count = Math.Min(perChunk, frames - (frame - inChunk));
        for (int channel = 0; channel < Channels; channel++)
        {
            Restore(channel, inChunk, count);
            for (int i = 0; i < Hop; i++)
            {
                double value = tail[channel][i] + wave[i].Real * Window[i];
                tail[channel][i] =
                    wave[Hop + i].Real * Window[Hop + i];
                // Najpierw środek w obu głośnikach, potem bok z różnym
                // znakiem.
                if (channel == 0)
                    samples[2 * i] = samples[2 * i + 1] = (float)value;
                else
                {
                    samples[2 * i] += (float)value;
                    samples[2 * i + 1] -= (float)value;
                }
            }
        }
        frame++;
        return true;
    }

    bool Unpack()
    {
        if (nextChunk + 4 > file.Length) return false;
        int length =
            BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(nextChunk));
        if (length <= 0 || length > file.Length - nextChunk - 4)
            return false;
        int count = Math.Min(perChunk, frames - frame);
        int expected = Channels * count * (Bands + Lines);
        bool whole = BrotliDecoder.TryDecompress(
            file.AsSpan(nextChunk + 4, length), plain, out int written);
        nextChunk += 4 + length;
        return whole && written == expected;
    }

    // Częstotliwości jednego okna z powrotem na dźwięk, w wave.
    void Restore(int channel, int inChunk, int count)
    {
        const double first = 0.5 + Hop / 2;
        double scale = Math.Sqrt(2.0 / Hop) / short.MaxValue;
        int steps = (channel * count + inChunk) * Bands;
        int numbers = Channels * count * Bands + channel * count * Lines;
        Array.Clear(wave);
        for (int band = 0; band < Bands; band++)
        {
            double step = scale
                * Math.Pow(2, (plain[steps + band] - StepZero) / 4.0);
            for (int k = Edges[band]; k < Edges[band + 1]; k++)
            {
                int number =
                    (sbyte)plain[numbers + k * count + inChunk];
                if (number != 0)
                    wave[k] = Complex.FromPolarCoordinates(
                        number * step, Math.PI * first * k / Hop);
            }
        }
        Transform(wave);
        for (int n = 0; n < wave.Length; n++)
            wave[n] *= Complex.FromPolarCoordinates(
                1, Math.PI * (n + first) / (2 * Hop));
    }

    // Odwrotna szybka transformata Fouriera, bez dzielenia przez długość.
    static void Transform(Complex[] data)
    {
        int size = data.Length;
        for (int i = 1, j = 0; i < size; i++)
        {
            int bit = size >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j |= bit;
            if (i < j) (data[i], data[j]) = (data[j], data[i]);
        }
        for (int half = 1; half < size; half *= 2)
        {
            int stride = Hop / half;
            for (int from = 0; from < size; from += 2 * half)
                for (int i = 0; i < half; i++)
                {
                    Complex a = data[from + i];
                    Complex b = data[from + i + half]
                        * Twiddles[i * stride];
                    data[from + i]        = a + b;
                    data[from + i + half] = a - b;
                }
        }
    }
}
