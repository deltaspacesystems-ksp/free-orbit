using Kosmos.Desktop;
using Kosmos.Windows;

// Do sprawdzania obrazu: gra działa, ale nic nie pojawia się na ekranie.
bool hidden = args.Contains("--ukryte");

return DesktopGame.Run(
    args,
    () => new Win32Window("Free Orbit", hidden),
    hidden ? _ => { } : Win32Window.ShowError);
