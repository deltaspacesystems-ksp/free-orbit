using System.Text;
using Kosmos.Desktop;
using Kosmos.Rendering;
using Kosmos.Sound;
using static Kosmos.Linux.X11;

namespace Kosmos.Linux;

/// <summary>
/// Okno X11. Pod Waylandem działa przez XWayland, który mają wszystkie
/// popularne środowiska.
/// </summary>
sealed unsafe class X11Window : IWindow
{
    const int StartWidth = 1280, StartHeight = 760;

    readonly nint display;
    readonly nint window;
    readonly nint closeRequest;
    bool closed;

    public X11Window(string title)
    {
        // Sterownik Vulkana może używać X11 z własnego wątku.
        XInitThreads();
        display = XOpenDisplay(null);
        if (display == 0)
            throw new InvalidOperationException(
                "No connection to the display (X11 or XWayland).");
        window = XCreateSimpleWindow(
            display, XDefaultRootWindow(display),
            0, 0, StartWidth, StartHeight, 0, 0, 0);
        fixed (byte* name = Encoding.UTF8.GetBytes(title + '\0'))
            XStoreName(display, window, name);

        // Bez tego krzyżyk okna zrywa połączenie i zabija proces.
        fixed (byte* name = "WM_DELETE_WINDOW"u8)
            closeRequest = XInternAtom(display, name, 0);
        nint protocol = closeRequest;
        XSetWMProtocols(display, window, &protocol, 1);

        XkbSetDetectableAutoRepeat(display, 1, null);
        XSelectInput(
            display,
            window,
            EventMask.KeyPress | EventMask.KeyRelease
                | EventMask.ButtonPress | EventMask.ButtonRelease
                | EventMask.PointerMotion | EventMask.StructureNotify
                | EventMask.FocusChange);
        XMapWindow(display, window);
    }

    public int Width { get; private set; } = StartWidth;
    public int Height { get; private set; } = StartHeight;
    public PlayerInput Input { get; } = new();

    public Renderer CreateRenderer() =>
        new("VK_KHR_xlib_surface"u8, CreateSurface);

    public ISpeaker OpenSpeaker() => new AlsaSpeaker();

    ulong CreateSurface(nint vulkan)
    {
        var info = new SurfaceCreateInfo
        {
            sType   = SurfaceCreateInfo.StructureType,
            display = display,
            window  = window,
        };
        ulong surface;
        int result = vkCreateXlibSurfaceKHR(vulkan, &info, null, &surface);
        return result == 0
            ? surface
            : throw new InvalidOperationException(
                $"Vulkan: error {result} while creating the window surface");
    }

    public bool ProcessEvents()
    {
        Event received;
        while (XPending(display) > 0)
        {
            XNextEvent(display, &received);
            Handle(&received);
        }
        return !closed;
    }

    public void Dispose()
    {
        XDestroyWindow(display, window);
        XCloseDisplay(display);
    }

    void Handle(Event* received)
    {
        switch (received->Type)
        {
            case EventType.KeyPress:
                Type(received);
                if (KeyFor(received) is { } pressed) Input.Press(pressed);
                break;
            case EventType.KeyRelease when KeyFor(received) is { } key:
                Input.Release(key);
                break;
            case EventType.FocusOut:
                Input.ReleaseAll();
                break;
            case EventType.ButtonPress:
                Input.MovePointer(
                    received->MouseX, received->MouseY, dragging: false);
                HandleButton(received->Button);
                break;
            case EventType.ButtonRelease
                when received->Button == LeftButton:
                Input.ReleasePointer();
                break;
            case EventType.ButtonRelease
                when received->Button == RightButton:
                Input.ReleaseSecond();
                break;
            case EventType.MotionNotify:
                Input.MovePointer(
                    received->MouseX, received->MouseY,
                    (received->HeldButtons & DragButtonsHeld) != 0);
                break;
            case EventType.ConfigureNotify:
                (Width, Height) = (received->Width, received->Height);
                break;
            case EventType.ClientMessage
                when received->MessageData == closeRequest:
                closed = true;
                break;
        }
    }

    // shortcut: XLookupString zna tylko Latin-1, więc polskich liter w imieniu
    // nie wpisze; zmienić na XIM, gdy pola będą służyć do czegoś więcej.
    void Type(Event* received)
    {
        const int size = 8;
        byte* text = stackalloc byte[size];
        int count = XLookupString(received, text, size, null, null);
        for (int i = 0; i < count; i++) Input.Type((char)text[i]);
    }

    // X11 zgłasza kółko myszy jako dwa dodatkowe przyciski.
    void HandleButton(uint button)
    {
        if (button == LeftButton) Input.PressPointer();
        if (button == RightButton) Input.PressSecond();
        if (button == WheelUp) Input.Scroll(1);
        if (button == WheelDown) Input.Scroll(-1);
    }

    // Keysymy liter to kody małych liter, reszta to stałe XK_*.
    static Key? KeyFor(Event* received) => XLookupKeysym(received, 0) switch
    {
        'w'    => Key.W,
        's'    => Key.S,
        'a'    => Key.A,
        'd'    => Key.D,
        'q'    => Key.Q,
        'e'    => Key.E,
        'z'    => Key.Z,
        'x'    => Key.X,
        'r'    => Key.R,
        'n'    => Key.N,
        'p'    => Key.P,
        'm'    => Key.M,
        'c'    => Key.C,
        'v'    => Key.V,
        '1'    => Key.Digit1,
        '2'    => Key.Digit2,
        '3'    => Key.Digit3,
        ','    => Key.Comma,
        '.'    => Key.Period,
        ' '    => Key.Space,
        0xFF08 => Key.Backspace,
        0xFF09 => Key.Tab,
        0xFF0D => Key.Enter,
        0xFF1B => Key.Escape,
        0xFF50 => Key.Home,
        0xFF51 => Key.Left,
        0xFF52 => Key.Up,
        0xFF53 => Key.Right,
        0xFF54 => Key.Down,
        0xFF57 => Key.End,
        0xFFFF => Key.Delete,
        0xFFC2 => Key.F5,
        0xFFC6 => Key.F9,
        0xFFE1 or 0xFFE2 => Key.Shift,
        0xFFE3 or 0xFFE4 => Key.Control,
        _      => null,
    };
}
