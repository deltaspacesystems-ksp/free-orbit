using System.Runtime.InteropServices;

namespace Kosmos.Linux;

/// <summary>
/// Funkcje i stałe X11 używane przez okno. Wartości z X.h, Xlib.h
/// i keysymdef.h, układ struktur dla systemu 64-bitowego.
/// </summary>
static unsafe class X11
{
    public const string VulkanLibrary = "libvulkan.so.1";
    const string Library = "libX11.so.6";

    public const uint LeftButton = 1, RightButton = 3;
    public const uint WheelUp = 4, WheelDown = 5;

    // Lewy albo prawy przycisk, Button1Mask i Button3Mask.
    public const uint DragButtonsHeld = (1 << 8) | (1 << 10);

    /// <summary>O czym okno chce wiedzieć.</summary>
    [Flags]
    public enum EventMask : long
    {
        KeyPress        = 1 << 0,
        KeyRelease      = 1 << 1,
        ButtonPress     = 1 << 2,
        ButtonRelease   = 1 << 3,
        PointerMotion   = 1 << 6,
        StructureNotify = 1 << 17,
        FocusChange     = 1 << 21,
    }

    /// <summary>Rodzaj zdarzenia.</summary>
    public enum EventType
    {
        KeyPress        = 2,
        KeyRelease      = 3,
        ButtonPress     = 4,
        ButtonRelease   = 5,
        MotionNotify    = 6,
        FocusOut        = 10,
        ConfigureNotify = 22,
        ClientMessage   = 33,
    }

    /// <summary>
    /// XEvent, czyli unia wszystkich zdarzeń; tylko używane pola.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 192)]
    public struct Event
    {
        [FieldOffset(0)] public EventType Type;

        // XKeyEvent, XButtonEvent i XMotionEvent mają wspólny początek.
        [FieldOffset(64)] public int MouseX;
        [FieldOffset(68)] public int MouseY;
        [FieldOffset(80)] public uint HeldButtons;
        [FieldOffset(84)] public uint Button;

        // XConfigureEvent.
        [FieldOffset(56)] public int Width;
        [FieldOffset(60)] public int Height;

        // XClientMessageEvent.
        [FieldOffset(56)] public nint MessageData;
    }

    /// <summary>VkXlibSurfaceCreateInfoKHR.</summary>
    public struct SurfaceCreateInfo
    {
        public const uint StructureType = 1000004000;

        public uint sType;
        public void* pNext;
        public uint flags;
        public nint display;
        public nint window;
    }

    [DllImport(Library)]
    public static extern int XInitThreads();

    [DllImport(Library)]
    public static extern nint XOpenDisplay(byte* name);

    [DllImport(Library)]
    public static extern int XCloseDisplay(nint display);

    [DllImport(Library)]
    public static extern nint XDefaultRootWindow(nint display);

    [DllImport(Library)]
    public static extern nint XCreateSimpleWindow(
        nint display,
        nint parent,
        int x,
        int y,
        uint width,
        uint height,
        uint borderWidth,
        nint border,
        nint background);

    [DllImport(Library)]
    public static extern int XDestroyWindow(nint display, nint window);

    [DllImport(Library)]
    public static extern int XStoreName(
        nint display, nint window, byte* title);

    [DllImport(Library)]
    public static extern int XSelectInput(
        nint display, nint window, EventMask events);

    [DllImport(Library)]
    public static extern int XMapWindow(nint display, nint window);

    [DllImport(Library)]
    public static extern nint XInternAtom(
        nint display, byte* name, int onlyIfExists);

    [DllImport(Library)]
    public static extern int XSetWMProtocols(
        nint display, nint window, nint* protocols, int count);

    [DllImport(Library)]
    public static extern int XkbSetDetectableAutoRepeat(
        nint display, int enable, int* supported);

    [DllImport(Library)]
    public static extern int XPending(nint display);

    [DllImport(Library)]
    public static extern int XNextEvent(nint display, Event* received);

    [DllImport(Library)]
    public static extern nint XLookupKeysym(Event* keyEvent, int index);

    [DllImport(Library)]
    public static extern int XLookupString(
        Event* keyEvent, byte* text, int size, nint* keysym, void* status);

    [DllImport(VulkanLibrary)]
    public static extern int vkCreateXlibSurfaceKHR(
        nint vulkan, SurfaceCreateInfo* info, void* allocator, ulong* surface);
}
