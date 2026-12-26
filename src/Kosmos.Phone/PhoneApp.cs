using System.Runtime.InteropServices;
using Kosmos.Desktop;
using Kosmos.Interface;

namespace Kosmos.Phone;

/// <summary>
/// Funkcje, które woła powloka/main.m. Wątek iOS-a tylko zgłasza zdarzenia,
/// a gra biegnie we własnym, więc ma tę samą pętlę co na komputerze.
/// </summary>
static unsafe class PhoneApp
{
    // Interpreter modów i Parallel potrzebują więcej niż domyślne 512 KB.
    const int StackSize = 16 << 20;

    static PhoneWindow? window;

    /// <summary>Uruchamia grę na warstwie Metalu.</summary>
    /// <param name="layer">CAMetalLayer.</param>
    /// <param name="width">Szerokość, piksele.</param>
    /// <param name="height">Wysokość, piksele.</param>
    /// <param name="documents">
    /// Folder widoczny w aplikacji Pliki, UTF-8; leżą w nim mody gracza.
    /// </param>
    /// <param name="count">Liczba parametrów.</param>
    /// <param name="arguments">Parametry; pierwszy to nazwa gry.</param>
    /// <param name="ended">
    /// Co zawołać na końcu, z opisem błędu w UTF-8 albo z null.
    /// </param>
    [UnmanagedCallersOnly(EntryPoint = "fo_start")]
    static void Start(
        nint layer, int width, int height, byte* documents,
        int count, byte** arguments,
        delegate* unmanaged<byte*, void> ended)
    {
        UseProgramFolder();
        string[] given = Read(count, arguments);
        string mods = Path.Combine(
            Marshal.PtrToStringUTF8((nint)documents)!, "mods");
        window = new(layer, width, height);
        PhoneWindow opened = window;
        new Thread(() => Play(given, opened, mods, ended), StackSize)
        {
            Name = "gra",
        }.Start();
    }

    static void Play(
        string[] arguments, PhoneWindow opened, string mods,
        delegate* unmanaged<byte*, void> ended)
    {
        string? problem = null;
        try
        {
            Directory.CreateDirectory(mods);
            DesktopGame.Run(
                arguments, () => opened, message => problem = message, mods);
        }
        catch (Exception e)
        {
            problem = e.Message;
        }
        opened.Close();
        nint text = Marshal.StringToCoTaskMemUTF8(problem);
        ended((byte*)text);
        Marshal.FreeCoTaskMem(text);
    }

    /// <summary>Same testy, bez okna.</summary>
    /// <returns>Kod wyjścia programu.</returns>
    [UnmanagedCallersOnly(EntryPoint = "fo_test")]
    static int Test(int count, byte** arguments)
    {
        UseProgramFolder();
        string[] given = Read(count, arguments);
        int result = 1;
        var thread = new Thread(
            () => result = DesktopGame.Run(
                given, () => throw new NotSupportedException(), _ => { }),
            StackSize);
        thread.Start();
        thread.Join();
        return result;
    }

    // Mody leżą obok programu, a nie obok biblioteki w folderze Frameworks.
    static void UseProgramFolder() => AppContext.SetData(
        "APP_CONTEXT_BASE_DIRECTORY",
        Path.GetDirectoryName(Environment.ProcessPath) + "/");

    static string[] Read(int count, byte** arguments) =>
    [
        .. Enumerable.Range(1, Math.Max(count - 1, 0)).Select(
            i => Marshal.PtrToStringUTF8((nint)arguments[i])!),
    ];

    /// <summary>
    /// Ekran się obrócił albo zmienił rozmiar; inset to pas przy krótszych
    /// krawędziach zajęty przez wyspę z kamerą. Wszystko w pikselach.
    /// island mówi, po której stronie jest wyspa: -1, 1 albo 0 = nie ma.
    /// </summary>
    [UnmanagedCallersOnly(EntryPoint = "fo_resize")]
    static void Resize(int width, int height, int inset, int island) =>
        window?.Resize(width, height, inset, island);

    /// <summary>Czy gra muzyka z innego programu; 0 albo 1.</summary>
    [UnmanagedCallersOnly(EntryPoint = "fo_others_play")]
    static void OthersPlay(int others) => window?.Hear(others != 0);

    /// <summary>Ruch palca; phase jak w <see cref="TouchPhase"/>.</summary>
    [UnmanagedCallersOnly(EntryPoint = "fo_touch")]
    static void Touch(long finger, int phase, float x, float y) =>
        window?.Report(finger, (TouchPhase)phase, x, y);

    /// <summary>Wpisany znak UTF-16; 8 kasuje, a 10 zatwierdza.</summary>
    [UnmanagedCallersOnly(EntryPoint = "fo_type")]
    static void Type(ushort character) => window?.Type((char)character);

    /// <summary>Czy pokazać klawiaturę.</summary>
    [UnmanagedCallersOnly(EntryPoint = "fo_typing")]
    static int Typing() => window is { Typing: true } ? 1 : 0;

    /// <summary>
    /// Gra zeszła z ekranu albo na niego wróciła. Przy zejściu czeka, aż
    /// skończy rysować, bo w tle iOS zabija programy używające karty.
    /// </summary>
    [UnmanagedCallersOnly(EntryPoint = "fo_active")]
    static void SetActive(int active) => window?.SetActive(active != 0);
}
