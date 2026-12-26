using System.Numerics;
using System.Text.Json;
using Kosmos.Desktop;
using Kosmos.Interface;
using Kosmos.Rendering;

namespace Kosmos;

// To, czego potrzebuje telefon: dotyk i mapy bez formatów BC.
public static partial class SelfCheck
{
    static void CheckTouch()
    {
        var input = new PlayerInput();
        var pad = new TouchPad(input);
        pad.Touch(1, TouchPhase.Down, 100, 100);
        pad.Touch(1, TouchPhase.Moved, 180, 100);
        Controls dragged = pad.AddTo(input.TakeControls(), 0.1f);
        pad.Touch(2, TouchPhase.Down, 280, 100);
        pad.Touch(2, TouchPhase.Moved, 380, 100);
        Controls pinched = input.TakeControls();
        pad.Forget();
        Controls lifted = input.TakeControls();
        Check(
            "palec obraca kamerę, a dwa przybliżają",
            dragged is { DragX: 80, Pointer.Pressed: true, Zoom: 0 }
                && MathF.Abs(pinched.Zoom - 6) < 0.01f && pinched.DragX == 0
                && lifted.Pointer.Released,
            $"obrót o {dragged.DragX} px, zbliżenie o {pinched.Zoom:F1}");

        pad.Touch(3, TouchPhase.Down, 50, 50);
        pad.AddTo(default, 0.5f);
        Check(
            "przytrzymany palec pyta o część",
            input.TakeControls().Pointer.Asked, "po 0.5 s");
        CheckBlocks();
        CheckSettings();
    }

    // Ustawienia przechodzą przez plik, a wartość spoza listy nie szkodzi.
    static void CheckSettings()
    {
        Settings low = new Settings().WithQuality(0);
        Settings own = low.With(Option.Trees, 1).With(Option.Size, 7);
        Settings read = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(own, PlayerJson.Default.Settings),
            PlayerJson.Default.Settings)!;
        Check(
            "ustawienia obrazu wracają z pliku",
            low.Quality == 0 && low.WithQuality(2).Quality == 2
                && read.Quality == -1 && read[Option.Trees] == 1
                && read[Option.Size] == Option.Size.Usual,
            $"jakość {Option.Levels[low.Quality]}, "
                + $"{read.Choices!.Count} zapisanych");
    }

    // Blok z ręcznie policzonym wynikiem: czerwień, zieleń i dwie barwy
    // pośrednie, a w BC3 także krycie.
    static void CheckBlocks()
    {
        byte[] block =
        [
            200, 100, 0b_00_001_000, 0, 0, 0, 0, 0,
            0x00, 0xF8, 0xE0, 0x07, 0b_11_10_01_00, 0, 0, 0,
        ];
        var pixels = new byte[4 * 4 * 4];
        BlockDecoder.Decode(block, hasAlpha: true, 4, pixels);
        byte[] expected =
        [
            255, 0, 0, 200, 0, 255, 0, 100, 170, 85, 0, 200, 85, 170, 0, 200,
        ];
        Check(
            "mapy rozpakowane bez karty są takie same",
            pixels.AsSpan(0, 16).SequenceEqual(expected),
            string.Join(" ", pixels.Take(16)));
    }
}
