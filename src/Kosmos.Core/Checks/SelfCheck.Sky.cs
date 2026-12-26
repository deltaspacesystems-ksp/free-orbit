using System.Buffers.Binary;
using Kosmos.Sound;

namespace Kosmos;

public static partial class SelfCheck
{
    static void CheckSky(Content core)
    {
        if (core.Sky is not { } sky)
            throw new InvalidDataException("nie ma nieba w sky/");
        byte[] stars = sky.Read().Stars;

        // Syriusz w układzie gry: długość ekliptyczna 104,08 i szerokość
        // -39,61 stopnia. Jest najjaśniejszy, więc musi być akurat tam.
        Vector3D sirius = Body.Toward(-39.605, 104.081);
        int cell = CellOf(sirius);
        int brightest = Enumerable.Range(0, StarMap.Cells * StarMap.Cells)
            .MaxBy(i => Field(stars, i, 2));
        int away = Math.Max(
            Math.Abs(cell % StarMap.Cells - brightest % StarMap.Cells),
            Math.Abs(cell / StarMap.Cells - brightest / StarMap.Cells));
        Check(
            "Syriusz jest na swoim miejscu",
            away <= 1,
            $"{away} komórek od obliczonego miejsca");

        AsteroidBelt belt = core.Belt!;
        const double au = 1.495978707e11, starMu = 1.32712440041e20;
        double[] distances = [.. Enumerable.Range(0, belt.Count)
            .Select(i => belt.PlaceAt(i, 0, starMu).Length / au)
            .Order()];
        double middle = distances[distances.Length / 2];
        Check(
            "pas planetoid leży między Marsem a Jowiszem",
            middle is > 2.1 and < 3.6,
            $"{belt.Count} ciał, mediana odległości {middle:F2} au");
    }

    static int CellOf(Vector3D d)
    {
        double sum = Math.Abs(d.X) + Math.Abs(d.Y) + Math.Abs(d.Z);
        double x = d.X / sum, y = d.Y / sum;
        if (d.Z < 0)
            (x, y) = (
                (1 - Math.Abs(y)) * (x < 0 ? -1 : 1),
                (1 - Math.Abs(x)) * (y < 0 ? -1 : 1));
        int Cell(double place) => (int)((place + 1) / 2 * StarMap.Cells);
        return Cell(y) * StarMap.Cells + Cell(x);
    }

    // Pole gwiazdy z pierwszej warstwy.
    static ushort Field(byte[] stars, int cell, int field) =>
        BinaryPrimitives.ReadUInt16LittleEndian(
            stars.AsSpan(cell * 8 + field * 2));

    static void CheckMusic(Content core)
    {
        var samples = new float[2 * Track.Hop];
        foreach (Track track in core.Tracks.Values.OrderBy(t => t.Title))
        {
            track.Rewind();
            int windows = 0;
            double loudest = 0, energy = 0;
            // Pół minuty wystarczy; całość trwałaby kilka sekund na utwór.
            while (windows < 30 * Track.Rate / Track.Hop
                && track.Read(samples))
            {
                windows++;
                foreach (float sample in samples)
                {
                    loudest = Math.Max(loudest, Math.Abs(sample));
                    energy += sample * sample;
                }
            }
            track.Close();
            double loud = Math.Sqrt(energy / (windows * samples.Length));
            Check(
                $"utwór „{track.Title}”, {track.Author}",
                windows > 100 && loudest < 1.3 && loud > 1e-3,
                $"{track.Seconds:F0} s, średnio "
                    + $"{20 * Math.Log10(loud):F0} dB, "
                    + $"szczyt {20 * Math.Log10(loudest):F0} dB");
        }
    }
}
