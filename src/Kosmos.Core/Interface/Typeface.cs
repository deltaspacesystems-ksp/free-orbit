namespace Kosmos.Interface;

/// <summary>Krój pisma interfejsu, do wyboru w ustawieniach.</summary>
/// <param name="Name">Nazwa na ekranie i w pliku ustawień.</param>
/// <param name="File">Font wbudowany w program.</param>
/// <param name="Line">
/// Pełna wysokość pisma w wysokościach wielkiej litery.
/// </param>
/// <param name="Above">Odstęp nad wielką literą, w tej samej mierze.</param>
sealed record Typeface(string Name, string File, float Line, float Above)
{
    /// <summary>Kroje do wyboru; pierwszy jest domyślny.</summary>
    // Miary to (ascent - descent) / capHeight i (ascent - capHeight)
    // / capHeight z plików fontów.
    public static readonly Typeface[] All =
    [
        new("JetBrains Mono", "jetbrains-mono.ttf", 1320f / 730, 290f / 730),
        new("Inter", "inter.ttf", 2478f / 1490, 494f / 1490),
    ];

    /// <summary>Wczytuje font z programu.</summary>
    public byte[] Read()
    {
        using Stream stream = typeof(Typeface).Assembly
            .GetManifestResourceStream(File)
            ?? throw new FileNotFoundException($"Missing font {File}.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}
