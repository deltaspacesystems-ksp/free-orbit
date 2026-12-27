using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Kosmos.Desktop;
using Kosmos.Rendering;
using Kosmos.Sound;
using static Kosmos.Windows.Win32;

namespace Kosmos.Windows;

/// <summary>Okno Windows. W procesie może być tylko jedno.</summary>
sealed unsafe class Win32Window : IWindow
{
    const int StartWidth = 1280, StartHeight = 760;
    const int HiddenWidth = 1600, HiddenHeight = 930;
    const int OffScreen = -20000;       // px, dalej niż jakikolwiek monitor

    // System woła statyczną funkcję, a ona musi trafić do obiektu.
    static Win32Window? current;

    readonly nint module = GetModuleHandleW(null);
    readonly nint handle;
    bool closed;

    /// <param name="title">Napis na pasku okna.</param>
    /// <param name="hidden">
    /// Okno poza ekranem, bez miejsca na pasku zadań i bez przejmowania
    /// klawiatury. Całkiem niewidocznego system by nie rysował.
    /// </param>
    public Win32Window(string title, bool hidden)
    {
        current = this;
        SetProcessDpiAwarenessContext(DpiPerMonitorAware);
        fixed (char* name = title)
        {
            var windowClass = new WindowClass
            {
                size      = (uint)sizeof(WindowClass),
                procedure = &OnMessage,
                instance  = module,
                cursor    = LoadCursorW(0, ArrowCursor),
                className = name,
            };
            if (RegisterClassExW(&windowClass) == 0) throw LastError();
            int corner = hidden ? OffScreen : DefaultPosition;
            handle = CreateWindowExW(
                hidden ? ToolWindow | NoActivate : 0,
                name, name, OverlappedWindow | Visible,
                corner, corner,
                hidden ? HiddenWidth : StartWidth,
                hidden ? HiddenHeight : StartHeight,
                0, 0, module, null);
            if (handle == 0) throw LastError();
        }
    }

    public int Width { get; private set; }
    public int Height { get; private set; }
    public PlayerInput Input { get; } = new();

    static Win32Exception LastError() => new(Marshal.GetLastSystemError());

    /// <summary>Okienko z błędem, bez okna gry.</summary>
    public static void ShowError(string message)
    {
        fixed (char* text = message, title = "Free Orbit")
            MessageBoxW(0, text, title, ErrorIcon);
    }

    public Renderer CreateRenderer() =>
        new("VK_KHR_win32_surface"u8, CreateSurface);

    public ISpeaker OpenSpeaker() => new WaveSpeaker();

    ulong CreateSurface(nint vulkan)
    {
        var info = new SurfaceCreateInfo
        {
            sType    = SurfaceCreateInfo.StructureType,
            instance = module,
            window   = handle,
        };
        ulong surface;
        int result = vkCreateWin32SurfaceKHR(vulkan, &info, null, &surface);
        return result == 0
            ? surface
            : throw new InvalidOperationException(
                $"Vulkan: error {result} while creating the window surface");
    }

    public bool ProcessEvents()
    {
        QueuedMessage message;
        while (PeekMessageW(&message, 0, 0, 0, RemoveFromQueue) != 0)
        {
            TranslateMessage(&message);
            DispatchMessageW(&message);
        }
        return !closed;
    }

    public void Dispose() => DestroyWindow(handle);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static nint OnMessage(nint window, uint message, nint w, nint l) =>
        current!.Handle((Message)message, w, l)
            ? 0
            : DefWindowProcW(window, message, w, l);

    // Zwraca false, gdy resztę ma zrobić system.
    bool Handle(Message message, nint w, nint l)
    {
        int low = (short)l, high = (short)(l >> 16);
        switch (message)
        {
            case Message.Close:
                // Okno musi przeżyć renderer, więc niszczy je Dispose.
                closed = true;
                return true;
            case Message.Size:
                (Width, Height) = ((ushort)low, (ushort)high);
                return true;
            case Message.KillFocus:
                Input.ReleaseAll();
                return false;
            case Message.KeyDown when KeyFor(w) is { } key:
                Input.Press(key);
                return true;
            case Message.KeyUp when KeyFor(w) is { } key:
                Input.Release(key);
                return true;
            case Message.Char:
                Input.Type((char)w);
                return true;
            case Message.LeftButtonDown or Message.RightButtonDown:
                Input.MovePointer(low, high, dragging: false);
                if (message == Message.LeftButtonDown) Input.PressPointer();
                else Input.PressSecond();
                SetCapture(handle);
                return true;
            case Message.LeftButtonUp or Message.RightButtonUp:
                if (message == Message.LeftButtonUp) Input.ReleasePointer();
                else Input.ReleaseSecond();
                ReleaseCapture();
                return true;
            case Message.MouseMove:
                Input.MovePointer(low, high, (w & AnyButtonHeld) != 0);
                return true;
            case Message.MouseWheel:
                Input.Scroll((short)(w >> 16) / WheelNotch);
                return true;
            default:
                return false;
        }
    }

    // Litery i cyfry mają kody takie jak znaki, reszta to stałe VK_*.
    static Key? KeyFor(nint virtualKey) => virtualKey switch
    {
        'W'  => Key.W,
        'S'  => Key.S,
        'A'  => Key.A,
        'D'  => Key.D,
        'Q'  => Key.Q,
        'E'  => Key.E,
        'Z'  => Key.Z,
        'X'  => Key.X,
        'R'  => Key.R,
        'N'  => Key.N,
        'P'  => Key.P,
        'M'  => Key.M,
        'C'  => Key.C,
        'V'  => Key.V,
        '1'  => Key.Digit1,
        '2'  => Key.Digit2,
        '3'  => Key.Digit3,
        0x08 => Key.Backspace,
        0x09 => Key.Tab,
        0x0D => Key.Enter,
        0x10 => Key.Shift,
        0x11 => Key.Control,
        0x1B => Key.Escape,
        0x20 => Key.Space,
        0x23 => Key.End,
        0x24 => Key.Home,
        0x25 => Key.Left,
        0x26 => Key.Up,
        0x27 => Key.Right,
        0x28 => Key.Down,
        0x2E => Key.Delete,
        0x74 => Key.F5,
        0x78 => Key.F9,
        0xBC => Key.Comma,
        0xBE => Key.Period,
        _    => null,
    };
}
