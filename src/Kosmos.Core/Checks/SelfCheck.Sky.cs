using System.Buffers.Binary;
using Kosmos.Network;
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

        CheckCloudField(core.Clouds!.Read());
        CheckPlan(core);
    }

    // Czerwony kanał to odległość od brzegu małych cumulusów: powyżej połowy
    // jest wnętrze chmury.
    static void CheckCloudField(byte[] texels)
    {
        const int points = CloudField.Side * CloudField.Side;
        double Covered(int from, int to) =>
            Enumerable.Range(0, points).Count(column =>
                Enumerable.Range(from, to - from).Any(layer =>
                    texels[4 * (layer * points + column)] > 127))
            / (double)points;
        double all = Covered(0, CloudField.High);
        double top = Covered(CloudField.High * 3 / 4, CloudField.High);
        Check(
            "chmury z symulacji mają przerwy i nie sięgają sufitu",
            all is > 0.1 and < 0.6 && top < 0.05,
            $"zakrywają {all:P0}, wysoko {top:P0}");
    }

    static void CheckPlan(Content core)
    {
        byte[] plan = core.Plans["canaveral"].Read();
        const double half = 26_000;
        // Ile lądu jest w miejscu podanym w metrach na wschód i północ.
        double LandAt(double east, double north)
        {
            int Cell(double place) =>
                (int)((place / half + 1) / 2 * SitePlan.Side);
            int i = Cell(-north) * SitePlan.Side + Cell(east);
            return Math.Min(plan[4 * i + 3] / 128.0, 1);
        }
        double dry = LandAt(0, 0), sea = LandAt(5000, 0),
            river = LandAt(-1500, -9000);
        Building[] drowned =
        [
            .. core.Sites["canaveral"].Buildings.Where(b =>
                LandAt(b.East, b.North) < 0.5),
        ];
        Check(
            "Canaveral stoi na lądzie między oceanem a rzeką",
            dry == 1 && sea == 0 && river == 0 && drowned.Length == 0,
            $"w wodzie: {string.Join(", ", drowned.Select(b => b.Model))}");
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
        CheckEngineSound(core);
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

    // Średnia głośność i szczyt po rozkręceniu się głosu.
    static (double Loud, double Peak) Listen(EngineTone tone)
    {
        var engines = new EngineSound { Tone = tone };
        var samples = new float[2 * Track.Hop];
        double energy = 0, peak = 0;
        const int windows = 120, first = 40;
        for (int i = 0; i < windows; i++)
        {
            Array.Clear(samples);
            engines.AddTo(samples);
            if (i < first) continue;
            energy += samples.Sum(sample => (double)sample * sample);
            peak = Math.Max(peak, samples.Max(Math.Abs));
        }
        return (
            Math.Sqrt(energy / ((windows - first) * samples.Length)), peak);
    }

    static void CheckEngineSound(Content core)
    {
        var world = new World(core);
        Loadout at = LaunchFrom(world, "husarz");
        Craft craft = world.Spawn(at.RocketId, at.Body, at.Site);
        EngineTone off = EngineTone.Of(craft, 100);
        world.Apply(craft.Id, new(default, 1));
        EngineTone near = EngineTone.Of(craft, 100);
        EngineTone far = EngineTone.Of(craft, 3000);
        (double loud, double peak) = Listen(near);
        double quiet = Listen(far).Loud;
        Check(
            "silniki słychać, a z daleka ciszej i głucho",
            off.Level == 0 && Listen(off).Peak == 0
                && loud is > 0.05 and < 0.5 && peak < 1
                && quiet < loud / 3 && far.Bright < near.Bright / 2,
            $"{20 * Math.Log10(loud):F0} dB, z 3 km "
                + $"{20 * Math.Log10(quiet):F0} dB, "
                + $"huk {near.Pitch:F0} Hz");

        var shake = new CameraShake();
        shake.Rest(1);
        for (int i = 0; i < 60; i++) shake.Feel(1, 1 / 60.0);
        double calm = shake.Size;
        for (int i = 0; i < 240; i++) shake.Feel(4, 1 / 60.0);
        double pressed = shake.Size;
        shake.Feel(0, 1 / 60.0);
        double jolted = shake.Size;
        for (int i = 0; i < 240; i++) shake.Feel(0, 1 / 60.0);
        Check(
            "przeciążenie trzęsie kamerą, a spokojny lot nie",
            calm < 1e-6 && pressed > 0.002 && jolted > pressed
                && shake.Size < 1e-4,
            $"4 g: {1000 * pressed:F1} mrad, "
                + $"szarpnięcie: {1000 * jolted:F1} mrad");
    }
}
