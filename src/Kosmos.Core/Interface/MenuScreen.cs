using System.Numerics;
using Kosmos.Rendering;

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

    // Lista gaśnie w prawo na tej szerokości.
    const float ShadeWidth = 1.9f * SheetWidth;

    // Najwyżej tyle rakiet naraz; dalsze widać po przewinięciu wyborem.
    const int RocketRows = 6;

    static readonly (string Keys, string Meaning)[] Help =
    [
        ("WSAD, QE", "obrót"),
        ("Shift, Ctrl", "ciąg"),
        ("Z, X", "pełny ciąg, stop"),
        ("1, 2, 3", "przód, tył, pion"),
        (", .", "tempo czasu"),
        ("M, Tab", "mapa, następne ciało"),
        ("mysz, kółko", "kamera"),
    ];

    // W kolejności Forecast, od Clear.
    static readonly string[] Forecasts =
    [
        "czyste niebo", "kłębiaste chmury", "niskie warstwy", "deszcz",
        "burza",
    ];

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
    /// <returns>Czy kliknięto grę w sieci.</returns>
    public bool DrawMain(
        IReadOnlyList<Choice> rockets,
        ref int rocket,
        IReadOnlyList<Choice> sites,
        ref int site,
        ref Forecast forecast,
        IReadOnlyList<string> errors)
    {
        float y = DrawSheet("Free Orbit");
        y = List("Rakieta", rockets, ref rocket, y, RocketRows);
        int fitting = (int)((ui.Height - 235 - y) / RowHeight);
        y = List("Start", sites, ref site, y + 22, fitting);
        var weather = new Area(Margin, y + 16, Inside, RowHeight);
        if (ui.Button(weather, "Pogoda", Tone.List,
            note: Forecasts[forecast - Forecast.Clear]))
            forecast = forecast == Forecast.Storm
                ? Forecast.Clear
                : forecast + 1;

        var start = new Area(Margin, ui.Height - 78, Inside, 36);
        if (ui.Button(start, "Na platformę", Tone.Main, note: "Enter",
            size: 9.5f)) act(Command.Confirm);
        for (int i = 0; i < errors.Count; i++)
            ui.Text(
                $"Mod pominięty: {errors[i]}", SheetWidth + 16,
                16 + 16 * i, SmallText, Palette.Signal, shadow: 0.7f);
        return ui.Button(
            start with { Y = start.Y - 34, Height = RowHeight },
            "Gra w sieci", Tone.List, note: "");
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
            row, joining ? "Łączenie…" : "Dołącz", Tone.Main, note: "Enter")
            && !joining) act(Command.Confirm);
        row = row with { Y = row.Bottom + 30, Height = RowHeight };
        if (ui.Button(row, "Wróć", Tone.List, note: "Esc"))
            act(Command.Pause);
    }

    // Tło z tytułem; zwraca wysokość, od której jest miejsce na treść.
    float DrawSheet(string title)
    {
        ui.Take(new(0, 0, SheetWidth, ui.Height));
        ui.Shade(
            new(0, 0, ShadeWidth, ui.Height),
            Palette.Shade with { W = 0.97f }, new(1, 0, 1, 1));
        ui.Text(title, TextStart, 34, 21, Palette.Light);
        ui.Text(
            $"obraz {renderer.Scale * 100:F0}%, "
                + $"{renderer.GpuMilliseconds:F1} ms",
            TextStart, ui.Height - 24, 6.5f, Palette.Muted);
        return 92;
    }

    // Zwraca wysokość pod listą i opisem wybranej pozycji. Gdy pozycji jest
    // za dużo, lista przesuwa się razem z wyborem.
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
        int first = Math.Clamp(
            chosen - shown / 2, 0, choices.Count - shown);
        for (int number = first; number < first + shown; number++)
        {
            Choice choice = choices[number];
            var row = new Area(Margin, y, Inside, RowHeight);
            if (ui.Button(row, choice.Name, Tone.List, number == chosen,
                choice.Note)) chosen = number;
            y += RowHeight;
        }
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
    /// <param name="leave">Polecenie wyjścia do menu.</param>
    /// <param name="quit">Zamknięcie gry.</param>
    public void DrawPause(
        bool hasSave,
        string? invitation,
        bool shared,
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
            return ui.Button(row, label, Tone.List, note: note);
        }
        if (Next("Wróć do lotu", "Esc")) act(Command.Pause);
        if (Next("Zapisz", "F5")) act(Command.QuickSave);
        if (hasSave && Next("Wczytaj zapis", "F9")) act(Command.QuickLoad);
        if (Next("Zacznij od nowa", "R")) act(Command.Restart);
        if (Next(shared ? "Wyjdź z gry" : "Zmień rakietę", "")) leave();
        if (Next("Zamknij grę", "")) quit();

        y += 18;
        foreach (var (keys, meaning) in Help)
        {
            y += 19;
            ui.Text(keys, TextStart, y, SmallText, Palette.Light);
            ui.Text(meaning, TextStart + 92, y, SmallText, Palette.Muted);
        }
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
        (string what, string advice) = damage == Damage.Heat
            ? ("Rakieta spłonęła",
                "Wchodź w atmosferę bokiem i pod małym kątem")
            : ("Rakieta rozbita",
                $"Ląduj pionowo, najwyżej {Craft.SafeTouchdown:F0} m/s");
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
