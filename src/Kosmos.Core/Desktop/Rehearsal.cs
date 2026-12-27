using System.Diagnostics;
using System.Globalization;
using Kosmos.Rendering;

namespace Kosmos.Desktop;

/// <summary>
/// Próba: gra od razu ustawia statek w wybranym miejscu, zapisuje obrazy
/// z wybranych stron i się zamyka. Do szybkiego sprawdzania obrazu.
/// </summary>
/// <example>
/// <code>
/// FreeOrbit --ukryte --proba 74,7600,60 --kadr 90,10,200,3 --zrzuty C:/x
/// </code>
/// </example>
/// <param name="Height">Wysokość, km; 0 = na platformie.</param>
/// <param name="Speed">Prędkość na wschód, m/s.</param>
/// <param name="Lean">
/// Kąt nosa do lotu, stopnie: 0 = nosem do przodu, 90 = bokiem.
/// </param>
/// <param name="Weather">Pogoda wokół platformy.</param>
/// <param name="Site">Numer platformy: od 0, w kolejności menu.</param>
/// <param name="Star">Sinus wysokości gwiazdy; ujemny = noc.</param>
/// <param name="Rocket">
/// Rakieta, z --rakieta; brak = pierwsza z listy.
/// </param>
/// <param name="Dropped">Ile członów już odpadło, z --czlon.</param>
/// <param name="Open">Czy wszystko jest rozłożone, z --rozloz.</param>
/// <param name="Burn">
/// Czy lecieć na pełnym ciągu, z --ciag; inaczej bez paliwa.
/// </param>
/// <param name="Map">
/// Numer ciała na środku mapy, z --mapa; -1 = statek, brak = bez mapy.
/// </param>
/// <param name="Target">Numer ciała, do którego leci, z --cel.</param>
/// <param name="Scale">
/// Stała dokładność obrazu 0.3 do 2, z --skala; brak = dobierana sama.
/// </param>
/// <param name="Inset">
/// Pas z boku zasłonięty jak na telefonie, piksele, z --pas.
/// </param>
/// <param name="Screen">Ekran do pokazania, z --ekran: "ustawienia" albo
/// "pauza"; brak = lot.</param>
/// <param name="Turning">
/// O ile stopni na klatkę obraca się kamera, z --obrot; do szukania smug.
/// </param>
/// <param name="Steer">Trzymany ster pochylenia, -1 do 1, z --ster.
/// </param>
/// <param name="Release">Czy przed pierwszym obrazem odrzucić człon,
/// z --odrzuc.</param>
/// <param name="Shots">Kolejne obrazy.</param>
/// <param name="Folder">Folder, do którego trafią 1.bmp, 2.bmp...</param>
sealed record Rehearsal(
    double Height,
    double Speed,
    double Lean,
    Forecast Weather,
    int Site,
    double Star,
    string? Rocket,
    int Dropped,
    bool Open,
    bool Burn,
    int? Map,
    int? Target,
    float? Scale,
    int Inset,
    string? Screen,
    float Turning,
    float Steer,
    bool Release,
    IReadOnlyList<Rehearsal.Shot> Shots,
    string Folder)
{
    const float Step = 1 / 30f;         // s czasu gry na klatkę

    /// <summary>Jeden obraz.</summary>
    /// <param name="Yaw">Kąt kamery wokół statku, stopnie.</param>
    /// <param name="Pitch">Kąt kamery nad statkiem, stopnie.</param>
    /// <param name="Distance">Odległość kamery, m.</param>
    /// <param name="Seconds">Ile czasu gry upływa przed zdjęciem.</param>
    /// <param name="Aim">Środek obrazu, 0 = dysza, 1 = czubek.</param>
    /// <param name="X">Wskaźnik, 0..1 od lewej; ujemny = nie ma go.</param>
    /// <param name="Y">Wskaźnik, 0..1 od góry; klika prawym.</param>
    public readonly record struct Shot(
        double Yaw, double Pitch, double Distance, double Seconds,
        double Aim, double X, double Y);

    /// <summary>Czyta parametry programu.</summary>
    /// <returns>Null, gdy to nie próba.</returns>
    /// <exception cref="FormatException">Parametr nie jest liczbą.</exception>
    public static Rehearsal? From(string[] arguments)
    {
        double[][] AllOf(string name) =>
        [
            .. arguments.Zip(arguments.Skip(1))
                .Where(pair => pair.First == name)
                .Select(pair => pair.Second.Split(',')
                    .Select(n => double.Parse(
                        n, CultureInfo.InvariantCulture))
                    .ToArray()),
        ];
        if (!arguments.Contains("--proba")) return null;
        double[] usual = [0, 0, 90, (double)Forecast.Cumulus, 0, 0.38];
        double[] given = AllOf("--proba").FirstOrDefault([]);
        double[] start = [.. given, .. usual.Skip(given.Length)];
        var weather = (Forecast)start[3];
        if (weather is < Forecast.Clear or > Forecast.Storm)
            throw new FormatException("The weather is a number from 1 to 7.");
        string? After(string name) => arguments
            .SkipWhile(argument => argument != name).ElementAtOrDefault(1);
        return new(
            start[0], start[1], start[2], weather,
            (int)start[4], start[5], After("--rakieta"),
            int.Parse(
                After("--czlon") ?? "0", CultureInfo.InvariantCulture),
            arguments.Contains("--rozloz"),
            arguments.Contains("--ciag"),
            Number(After("--mapa")), Number(After("--cel")),
            After("--skala") is { } scale
                ? float.Parse(scale, CultureInfo.InvariantCulture) : null,
            Number(After("--pas")) ?? 0,
            After("--ekran"),
            float.Parse(
                After("--obrot") ?? "0", CultureInfo.InvariantCulture),
            float.Parse(
                After("--ster") ?? "0", CultureInfo.InvariantCulture),
            arguments.Contains("--odrzuc"),
            [
                .. AllOf("--kadr").Select(shot => new Shot(
                    shot[0], shot[1], shot[2], shot[3],
                    Or(shot, 4, 0.15),
                    Or(shot, 5, -1),
                    Or(shot, 6, -1))),
            ],
            After("--zrzuty") ?? ".");
    }

    static int? Number(string? text) => text == null
        ? null : int.Parse(text, CultureInfo.InvariantCulture);

    static double Or(double[] given, int place, double usual) =>
        place < given.Length ? given[place] : usual;

    /// <summary>Robi wszystkie obrazy.</summary>
    public void Play(Game game, Renderer renderer, IWindow window)
    {
        Directory.CreateDirectory(Folder);
        if (Scale is { } scale) renderer.KeepScale(scale);
        game.SideInset = Inset;
        game.IslandSide = Inset > 0 ? -1 : 0;
        game.Rehearse(
            Height * 1000, Speed, double.DegreesToRadians(Lean), Weather,
            Site, Star, Rocket, Dropped, Open, Burn);
        if (Map is { } body) game.ShowMap(body, Target);
        if (Screen != null) game.Show(Screen == "ustawienia");
        if (Release) game.Do(Command.Stage);
        for (int i = 0; i < Shots.Count; i++)
        {
            Shot shot = Shots[i];
            game.Watch(
                float.DegreesToRadians((float)shot.Yaw),
                float.DegreesToRadians((float)shot.Pitch),
                (float)shot.Distance, shot.Aim);
            double perFrame = 0;
            int frames = Math.Max((int)(shot.Seconds / Step), 2);
            // Smugi widać tylko, gdy tuż przed zdjęciem coś się rusza.
            int settled = Turning == 0 ? frames : Math.Max(frames - 30, 1);
            long started = Stopwatch.GetTimestamp();
            for (int frame = 1; frame <= frames; frame++)
            {
                if (frame == frames)
                    perFrame = Stopwatch.GetElapsedTime(started)
                        .TotalMilliseconds / (frames - 1);
                if (!window.ProcessEvents()) return;
                if (Turning != 0) Turn(game, shot, frame - frames);
                if (frame == settled) WaitForMaps(game, renderer, window);
                if (frame == frames)
                    renderer.SaveNext(
                        Path.Combine(Folder, $"{i + 1}.bmp"));
                game.Frame(
                    Step, HandOf(shot, frame == 1, window) with
                    {
                        Steer = new(Steer, 0, 0),
                    },
                    window.Width, window.Height);
            }
            Console.WriteLine(
                $"OBRAZ {i + 1}: {renderer.Scale * 100:F0}%, "
                + $"{renderer.GpuMilliseconds:F1} ms "
                + $"({renderer.StageTimes}), klatka co {perFrame:F1} ms");
        }
    }

    // Kamera w ruchu, która na zdjęciu stoi już tam, gdzie miała.
    void Turn(Game game, Shot shot, int frame) => game.Watch(
        float.DegreesToRadians((float)shot.Yaw + Turning * frame),
        float.DegreesToRadians((float)shot.Pitch),
        (float)shot.Distance, shot.Aim);

    static Controls HandOf(Shot shot, bool first, IWindow window) => new()
    {
        Pointer = new(
            (float)shot.X * window.Width, (float)shot.Y * window.Height,
            false, false, first && shot.X >= 0),
    };

    // Czas gry stoi, a mapy dochodzą do pełnych szczegółów. Potem jeszcze
    // kilka klatek, żeby zmierzyć samo rysowanie.
    static void WaitForMaps(Game game, Renderer renderer, IWindow window)
    {
        const int measured = 20;
        int left = measured;
        while (left > 0 && window.ProcessEvents())
        {
            game.Frame(
                0, new() { Pointer = new(-1, -1, false, false) },
                window.Width, window.Height);
            left = renderer.MapsReady ? left - 1 : measured;
        }
    }
}
