namespace Kosmos.Modding;

/// <summary>
/// To, co mody chcą pokazać. Nie należy do stanu świata, więc nie trafia do
/// zapisu.
/// </summary>
public sealed class ModScreen
{
    const int MostRows = 12, LongestText = 60, LongestNotice = 140;

    readonly List<(int Craft, string Label, string Value)> rows = [];
    string? notice;

    /// <summary>Wiersze z ostatniego taktu dla statku.</summary>
    public IEnumerable<(string Label, string Value)> RowsFor(Craft craft) =>
        rows.Where(row => row.Craft == craft.Id)
            .Select(row => (row.Label, row.Value));

    /// <summary>Oddaje ostatni komunikat; drugi raz już nie.</summary>
    public string? TakeNotice()
    {
        string? taken = notice;
        notice = null;
        return taken;
    }

    internal void Clear() => rows.Clear();

    internal void Notify(string text) =>
        notice = Shortened(text, LongestNotice);

    internal void Show(int craft, string label, string value)
    {
        if (rows.Count(row => row.Craft == craft) < MostRows)
            rows.Add((craft, Shortened(label), Shortened(value)));
    }

    static string Shortened(string text, int longest = LongestText) =>
        text.Length <= longest ? text : $"{text[..longest]}…";
}
