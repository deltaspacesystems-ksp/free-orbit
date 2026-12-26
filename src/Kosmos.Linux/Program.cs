using System.Diagnostics;
using System.Runtime.InteropServices;
using Kosmos.Desktop;
using Kosmos.Linux;
using Kosmos.Rendering;

// Ten sam loader Vulkana ma pod Linuksem inną nazwę pliku.
NativeLibrary.SetDllImportResolver(
    typeof(Renderer).Assembly,
    (name, assembly, path) => name == "vulkan-1"
        ? NativeLibrary.Load(X11.VulkanLibrary)
        : 0);

return DesktopGame.Run(
    args,
    () => new X11Window("Free Orbit"),
    ShowError,
    // Do środka AppImage nie da się pisać, więc mody gracza leżą osobno.
    Path.Combine(DesktopGame.PlayerFolder, "mods"));

// Program kliknięty w menedżerze plików nie ma konsoli. Które okienko jest
// dostępne, zależy od środowiska; gdy żadne, zostaje sam wpis w konsoli.
static void ShowError(string message)
{
    string[][] dialogs =
    [
        ["zenity", "--error", "--no-markup", "--title=Free Orbit",
            $"--text={message}"],
        ["kdialog", "--title", "Free Orbit", "--error", message],
        ["xmessage", message],
    ];
    foreach (string[] dialog in dialogs)
    {
        try
        {
            Process.Start(dialog[0], dialog[1..]).WaitForExit();
            return;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Nie ma takiego programu, próbujemy następnego.
        }
    }
}
