using System.Numerics;
using Kosmos.Rendering;
using Kosmos.Sound;

namespace Kosmos.Interface;

/// <summary>
/// Lista przy lewej krawędzi, na widoku, który tam ciemnieje: wybór rakiety
/// i miejsca startu albo pauza. Reszta ekranu zostaje dla gry.
/// </summary>
/// <param name="ui">Interfejs, na którym rysuje.</param>
/// <param name="renderer">Skąd wziąć czas rysowania klatki.</param>
/// <param name="act">Wykonuje polecenie po kliknięciu przycisku.</param>
sealed class MenuScreen(Ui ui, Renderer renderer, Action<Command> act)
{
    /// <summary>Szerokość listy.</summary>
    public const float SheetWidth = 300;

    const float Margin = 24, RowHeight = 27, SmallText = 7.5f;
    const float Inside = SheetWidth - 2 * Margin;

    // Wcięcie tekstu w wierszach, takie samo dla podpisów.
    const float TextStart = Margin + 10;

    // Tło listy jest ciemne pod napisami i dopiero za nimi gaśnie.
    const float ShadeWidth = 1.9f * SheetWidth;
    const float ShadeStrength = 0.93f, ShadeSolid = 1.7f;

    // Najwyżej tyle rakiet naraz; dalsze widać po przewinięciu.
    const int RocketRows = 6;

    static readonly (string Keys, string Meaning)[] Help =
    [
        ("WSAD, QE", "obrót"),
        ("Shift, Ctrl", "ciąg"),
        ("Z, X", "pełny ciąg, stop"),
        ("spacja", "odrzuca człon"),
        ("1, 2, 3", "przód, tył, pion"),
        (", .", "tempo czasu"),
        ("M, Tab", "mapa, następne ciało"),
        ("mysz, kółko", "kamera"),
        ("prawy klik", "menu części"),
    ];

    // W kolejności Forecast, od Clear.
    static readonly string[] Forecasts =
    [
        "czyste niebo", "kłębiaste chmury", "baranki", "wysokie kłęby",
        "niskie warstwy", "deszcz", "burza",
    ];

    const int VolumeStep = 20;      // procent na kliknięcie

    // Wysokość treści ustawień, zmierzona w poprzedniej klatce.
    float settingsHeight;

    // Co było wybrane w poprzedniej klatce, po tytule listy.
    readonly Dictionary<string, int> shownChoices = [];

    /// <summary>Jedna pozycja do wyboru na liście.</summary>
    /// <param name="Name">Nazwa.</param>
    /// <param name="Note">Dopisek w tym samym wierszu.</param>
    /// <param name="Detail">Opis pod listą, gdy jest wybrana.</param>
    public readonly record struct Choice(
        string Name, string Note, string Detail);

    /// <summary>Rysuje menu główne.</summary>
    /// <param name="rockets">Rakiety.</param>
    /// <param name="rocket">Numer wybranej; kliknięcie go zmienia.</param>
    /// <param name="sites">Miejsca startu.</param>
    /// <param name="site">Numer wybranego; kliknięcie go zmienia.</param>
    /// <param name="forecast">
    /// Pogoda na start; kliknięcie zmienia ją na następną.
    /// </param>
    /// <param name="errors">Pominięte mody z opisem błędu.</param>
    /// <param name="network">Otwiera grę w sieci.</param>
    /// <param name="settings">Otwiera ustawienia.</param>
    public void DrawMain(
        IReadOnlyList<Choice> rockets,
        ref int rocket,
        IReadOnlyList<Choice> sites,
        ref int site,
        ref Forecast forecast,
        IReadOnlyList<string> errors,
        Action network,
        Action settings)
    {
        float y = DrawSheet("Free Orbit");
        // Na małym ekranie lista rakiet oddaje miejsce miejscom startu.
        int rows = Math.Min(RocketRows, (int)((ui.Height - 440) / RowHeight));
        y = List("Rakieta", rockets, ref rocket, y, rows);
        int fitting = (int)((ui.Height - 262 - y) / RowHeight);
        y = List("Start", sites, ref site, y + 22, fitting);
        var weather = new Area(Margin, y + 16, Inside, RowHeight);
        if (ui.Button(weather, "Pogoda", Tone.List,
            note: Forecasts[forecast - Forecast.Clear]))
            forecast = forecast == Forecast.Storm
                ? Forecast.Clear
                : forecast + 1;

        var start = new Area(Margin, ui.Height - 78, Inside, 36);
        if (ui.Button(start, "Na platformę", Tone.Main, note: Key("Enter"),
            size: 9.5f)) act(Command.Confirm);
        for (int i = 0; i < errors.Count; i++)
            ui.Text(
                $"Mod pominięty: {errors[i]}", SheetWidth + 16,
                16 + 16 * i, SmallText, Palette.Signal, shadow: 0.7f);
        Area row = start with { Y = start.Y - 61, Height = RowHeight };
        if (ui.Button(row, "Gra w sieci", Tone.List, note: "")) network();
        row = row with { Y = row.Bottom };
        if (ui.Button(row, "Ustawienia", Tone.List, note: "")) settings();
    }

    /// <summary>Rysuje ustawienia.</summary>
    /// <param name="settings">Obecne ustawienia.</param>
    /// <param name="music">Muzyka; przycisk zmienia jej głośność.</param>
    /// <param name="othersPlay">Czy słychać muzykę innego programu.</param>
    /// <returns>Ustawienia po ewentualnym kliknięciu.</returns>
    public Settings DrawSettings(
        Settings settings, Music music, bool othersPlay)
    {
        const float headHeight = 34;
        float top = DrawSheet("Ustawienia") - 14;
        var back = new Area(Margin, ui.Height - 66, Inside, RowHeight);
        var area = new Area(Margin, top, Inside + 8, back.Y - top - 8);
        ui.Scroll("ustawienia", area, settingsHeight, null, start =>
        {
            float y = start;
            void Head(string title)
            {
                ui.Text(
                    title, TextStart, y + 15, SmallText, Palette.Muted);
                y += headHeight;
            }
            // Kliknięcie wybiera następną wartość.
            bool Row(string label, string value)
            {
                var row = new Area(Margin, y, Inside, RowHeight);
                y = row.Bottom;
                return ui.Button(row, label, Tone.List, note: value);
            }
            void Choose(Option option)
            {
                int now = settings[option];
                if (Row(option.Name, option.LabelOf(now)))
                    settings = settings.With(option, option.After(now));
            }

            Head("Obraz");
            int level = settings.Quality;
            if (Row("Jakość", level < 0 ? "własna" : Option.Levels[level]))
                settings = settings.WithQuality(
                    (level + 1) % Option.Levels.Length);
            foreach (Option option in Option.Picture) Choose(option);
            if (Row("Kąt widzenia", $"{settings.ViewDegrees}°"))
                settings = settings with
                {
                    ViewAngle = Settings.ViewAngles[
                        (settings.ViewNumber + 1)
                            % Settings.ViewAngles.Length],
                };
            Head("Interfejs");
            Choose(Option.Size);
            if (ui.Inset > 0) Choose(Option.Island);
            Typeface face = Typeface.All[settings.FaceNumber];
            if (Row("Pismo", face.Name))
                settings = settings with
                {
                    Font = Typeface.All[
                        (settings.FaceNumber + 1) % Typeface.All.Length]
                        .Name,
                };
            Head("Dźwięk");
            Choose(Option.Engines);
            int percent = (int)MathF.Round(settings.Loudness * 100);
            if (Row("Muzyka", percent == 0 ? "cisza" : $"{percent}%"))
                settings = settings with
                {
                    MusicVolume =
                        (percent + VolumeStep) % (100 + VolumeStep),
                };
            if (othersPlay) Row("Cicho, bo gra", "inny program");
            else if (music.Trouble is { } trouble)
                Row("Nie gra", trouble);
            else if (music.Playing is { } track
                && Row("Następny utwór", track.Title))
                music.Skip();
            settingsHeight = y - start;
        });
        DrawCredits(music.Tracks);
        if (ui.Button(back, "Wróć", Tone.List, note: Key("Esc")))
            act(Command.Pause);
        return settings;
    }

    // Na telefonie nie ma klawiszy, więc nie ma też ich nazw.
    string Key(string name) => ui.ByTouch ? "" : name;

    // Autorzy rzeczy, które nie powstały dla tej gry.
    void DrawCredits(IReadOnlyList<Track> tracks)
    {
        const float left = SheetWidth + 200, line = 15;
        float y = ui.Height - 60 - line * (tracks.Count + 4);
        ui.Shade(
            new(left - 12, y - 10, 412, ui.Height - y - 20),
            Palette.Shade with { W = 0.75f }, Vector4.One);
        void Line(string text, Vector4 color)
        {
            ui.Text(text, left, y, SmallText, color, shadow: 0.7f);
            y += line;
        }
        Line("Gwiazdy i Droga Mleczna: NASA/Goddard SVS, "
            + "Deep Star Maps 2020", Palette.Muted);
        Line("Orbity i obroty: NASA/JPL Horizons, SBDB i NAIF",
            Palette.Muted);
        if (tracks.Count == 0) return;
        y += line;
        Line("Muzyka", Palette.Light);
        foreach (Track track in tracks)
            Line($"{track.Title}, {track.Author}, {track.Licence}",
                Palette.Muted);
    }

    /// <summary>Rysuje zakładanie gry w sieci i dołączanie.</summary>
    /// <param name="choice">Wybrana rakieta i miejsce startu.</param>
    /// <param name="name">Imię gracza; pisanie je zmienia.</param>
    /// <param name="address">Adres gry; pisanie go zmienia.</param>
    /// <param name="joining">Czy właśnie trwa łączenie.</param>
    /// <param name="host">Zakłada grę.</param>
    public void DrawNetwork(
        string choice,
        ref string name,
        ref string address,
        bool joining,
        Action host)
    {
        const float height = 32;
        float y = DrawSheet("Gra w sieci");
        ui.Text(choice, TextStart, y, SmallText, Palette.Muted);
        var row = new Area(Margin, y + 42, Inside, height);
        ui.Field(row, "Imię", ref name, 16);
        row = row with { Y = row.Bottom + 14 };
        if (ui.Button(
            row, "Załóż grę", Tone.Toggle with { Plain = Palette.Fill }))
            host();
        row = row with { Y = row.Bottom + 52 };
        ui.Field(row, "Adres gry, do której dołączasz", ref address, 60);
        row = row with { Y = row.Bottom + 14 };
        if (ui.Button(
            row, joining ? "Łączenie…" : "Dołącz", Tone.Main,
            note: Key("Enter"))
            && !joining) act(Command.Confirm);
        row = row with { Y = row.Bottom + 30, Height = RowHeight };
        if (ui.Button(row, "Wróć", Tone.List, note: Key("Esc")))
            act(Command.Pause);
    }

    // Tło z tytułem; zwraca wysokość, od której jest miejsce na treść.
    float DrawSheet(string title)
    {
        ui.Take(new(0, 0, SheetWidth, ui.Height));
        ui.Shade(
            new(0, 0, ShadeWidth, ui.Height),
            Palette.Shade with { W = ShadeStrength },
            new(ShadeSolid, 0, 1, 1));
        ui.Text(title, TextStart, 34, 21, Palette.Light);
        ui.Text(
            $"wersja {BuildNumber.Value}, obraz {renderer.Scale * 100:F0}%, "
                + $"{renderer.GpuMilliseconds:F1} ms",
            TextStart, ui.Height - 24, 6.5f, Palette.Muted);
        return 92;
    }

    // Zwraca wysokość pod listą i opisem wybranej pozycji. Gdy pozycji jest
    // za dużo, lista się przewija, a po zmianie wyboru sama go pokazuje.
    float List(
        string title,
        IReadOnlyList<Choice> choices,
        ref int chosen,
        float y,
        int fitting)
    {
        ui.Text(title, TextStart, y, SmallText, Palette.Muted);
        y += 18;
        int shown = Math.Clamp(fitting, 1, choices.Count);
        int before = chosen, picked = chosen;
        bool moved = shownChoices.GetValueOrDefault(title, -1) != before;
        shownChoices[title] = before;
        // Pasek przewijania mieści się obok wierszy.
        var area = new Area(Margin, y, Inside + 8, shown * RowHeight);
        ui.Scroll(
            title, area, choices.Count * RowHeight,
            moved ? (before + 0.5f) * RowHeight : null,
            top =>
            {
                for (int number = 0; number < choices.Count; number++)
                {
                    Choice choice = choices[number];
                    var row = new Area(
                        Margin, top + number * RowHeight, Inside,
                        RowHeight);
                    if (ui.Button(row, choice.Name, Tone.List,
                        number == before, choice.Note)) picked = number;
                }
            });
        chosen = picked;
        y = area.Bottom;
        ui.Text(
            choices[chosen].Detail, TextStart, y + 9, SmallText,
            Palette.Muted);
        return y + 18;
    }

    /// <summary>Rysuje pauzę ze ściągą klawiszy.</summary>
    /// <param name="hasSave">Czy jest co wczytać.</param>
    /// <param name="invitation">
    /// Adres dla innych graczy albo null, gdy nie jest gospodarzem.
    /// </param>
    /// <param name="shared">Czy to gra w sieci, która trwa dalej.</param>
    /// <param name="arrange">Układanie przyrządów.</param>
    /// <param name="settings">Otwiera ustawienia.</param>
    /// <param name="leave">Polecenie wyjścia do menu.</param>
    /// <param name="quit">Zamknięcie gry.</param>
    public void DrawPause(
        bool hasSave,
        string? invitation,
        bool shared,
        Action arrange,
        Action settings,
        Action leave,
        Action quit)
    {
        float y = DrawSheet(shared ? "Gra trwa" : "Pauza");
        if (invitation != null)
        {
            ui.Text(
                "Adres dla innych graczy", TextStart, y, SmallText,
                Palette.Muted);
            ui.Text(invitation, TextStart, y + 16, 9.5f, Palette.Light);
            y += 46;
        }
        bool Next(string label, string note)
        {
            var row = new Area(Margin, y, Inside, RowHeight);
            y = row.Bottom;
            return ui.Button(row, label, Tone.List, note: Key(note));
        }
        if (Next("Wróć do lotu", "Esc")) act(Command.Pause);
        if (Next("Zapisz", "F5")) act(Command.QuickSave);
        if (hasSave && Next("Wczytaj zapis", "F9")) act(Command.QuickLoad);
        if (Next("Zacznij od nowa", "R")) act(Command.Restart);
        if (Next("Ułóż przyrządy", "")) arrange();
        if (Next("Ustawienia", "")) settings();
        if (Next(shared ? "Wyjdź z gry" : "Zmień rakietę", "")) leave();
        if (Next("Zamknij grę", "")) quit();

        if (ui.ByTouch) return;
        y += 18;
        foreach (var (keys, meaning) in Help)
        {
            y += 19;
            ui.Text(keys, TextStart, y, SmallText, Palette.Light);
            ui.Text(meaning, TextStart + 92, y, SmallText, Palette.Muted);
        }
    }

    /// <summary>Rysuje przyciski układania przyrządów.</summary>
    /// <param name="reset">Powrót do układu domyślnego.</param>
    public void DrawArranging(Action reset)
    {
        const float width = 116, gap = 5;
        float middle = ui.Width / 2, top = ui.Height * 0.4f;
        ui.Text(
            "Przeciągnij przyrząd, a za prawy dolny róg go powiększ",
            middle, top, 9.5f, Palette.Light, Align.Center, shadow: 0.8f);
        var done = new Area(middle - width - gap, top + 28, width, 32);
        if (ui.Button(done, "Gotowe", Tone.Main)) act(Command.Pause);
        if (ui.Button(
            done with { X = middle + gap }, "Domyślny",
            Tone.Toggle with { Plain = Palette.Shade })) reset();
    }

    /// <summary>Rysuje wiadomość po zniszczeniu statku.</summary>
    /// <param name="damage">Co się stało.</param>
    /// <param name="leave">Polecenie wyjścia do menu.</param>
    public void DrawLoss(Damage damage, Action leave)
    {
        const float height = 150, buttonWidth = 86;
        float middle = ui.Width / 2, top = ui.Height * 0.3f;
        ui.Shade(
            new(0, top - 60, ui.Width, height + 90),
            Palette.Shade with { W = 0.7f }, Vector4.One);
        (string what, string advice) = damage switch
        {
            Damage.Heat   => ("Rakieta spłonęła",
                "Wchodź w atmosferę bokiem i pod małym kątem"),
            Damage.Stress => ("Rakieta złamana",
                "W gęstym powietrzu trzymaj nos w stronę lotu"),
            Damage.Pressure => ("Rakieta zgnieciona",
                "Planeta gazowa nie ma gruntu, im głębiej, tym ciaśniej"),
            _             => ("Rakieta rozbita",
                $"Kadłub znosi uderzenia do {Craft.SafeTouchdown:F0} m/s"),
        };
        ui.Text(what, middle, top, 21, Palette.Light, Align.Center);
        ui.Text(
            advice, middle, top + 40, 9, Palette.Light with { W = 0.6f },
            Align.Center);

        var again = new Area(
            middle - buttonWidth - 5, top + 76, buttonWidth, 32);
        if (ui.Button(again, "Od nowa", Tone.Main)) act(Command.Restart);
        if (ui.Button(
            again with { X = middle + 5 }, "Menu",
            Tone.Toggle with { Plain = Palette.Fill })) leave();
    }
}
