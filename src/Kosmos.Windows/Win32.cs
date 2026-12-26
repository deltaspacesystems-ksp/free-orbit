using System.Runtime.InteropServices;

namespace Kosmos.Windows;

/// <summary>
/// Funkcje i stałe Windows używane przez okno. Wartości z winuser.h.
/// </summary>
static unsafe class Win32
{
    public const nint DpiPerMonitorAware = -4;
    public const nint ArrowCursor = 32512;
    public const uint OverlappedWindow = 0x00CF0000, Visible = 0x10000000;
    public const uint ToolWindow = 0x00000080, NoActivate = 0x08000000;
    public const int DefaultPosition = int.MinValue;
    public const uint RemoveFromQueue = 1;
    public const uint ErrorIcon = 0x10;
    public const nint AnyButtonHeld = 0x3;
    public const float WheelNotch = 120;

    /// <summary>Komunikaty WM_*.</summary>
    public enum Message : uint
    {
        Size            = 0x0005,
        KillFocus       = 0x0008,
        Close           = 0x0010,
        KeyDown         = 0x0100,
        KeyUp           = 0x0101,
        Char            = 0x0102,
        MouseMove       = 0x0200,
        LeftButtonDown  = 0x0201,
        LeftButtonUp    = 0x0202,
        RightButtonDown = 0x0204,
        RightButtonUp   = 0x0205,
        MouseWheel      = 0x020A,
    }

    /// <summary>WNDCLASSEXW.</summary>
    public struct WindowClass
    {
        public uint size;
        public uint style;
        public delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint>
            procedure;
        public int extraClassBytes;
        public int extraWindowBytes;
        public nint instance;
        public nint icon;
        public nint cursor;
        public nint background;
        public char* menuName;
        public char* className;
        public nint smallIcon;
    }

    /// <summary>MSG.</summary>
    public struct QueuedMessage
    {
        public nint window;
        public uint message;
        public nint w;
        public nint l;
        public uint time;
        public int x;
        public int y;
    }

    /// <summary>VkWin32SurfaceCreateInfoKHR.</summary>
    public struct SurfaceCreateInfo
    {
        public const uint StructureType = 1000009000;

        public uint sType;
        public void* pNext;
        public uint flags;
        public nint instance;
        public nint window;
    }

    [DllImport("kernel32")]
    public static extern nint GetModuleHandleW(char* name);

    [DllImport("user32")]
    public static extern int SetProcessDpiAwarenessContext(nint context);

    [DllImport("user32")]
    public static extern nint LoadCursorW(nint instance, nint id);

    [DllImport("user32")]
    public static extern ushort RegisterClassExW(WindowClass* windowClass);

    [DllImport("user32")]
    public static extern nint CreateWindowExW(
        uint extendedStyle,
        char* className,
        char* title,
        uint style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        void* parameter);

    [DllImport("user32")]
    public static extern int DestroyWindow(nint window);

    [DllImport("user32")]
    public static extern nint DefWindowProcW(
        nint window, uint message, nint w, nint l);

    [DllImport("user32")]
    public static extern int PeekMessageW(
        QueuedMessage* message, nint window, uint min, uint max, uint remove);

    [DllImport("user32")]
    public static extern int TranslateMessage(QueuedMessage* message);

    [DllImport("user32")]
    public static extern nint DispatchMessageW(QueuedMessage* message);

    [DllImport("user32")]
    public static extern nint SetCapture(nint window);

    [DllImport("user32")]
    public static extern int ReleaseCapture();

    [DllImport("user32")]
    public static extern int MessageBoxW(
        nint window, char* text, char* title, uint type);

    [DllImport("vulkan-1")]
    public static extern int vkCreateWin32SurfaceKHR(
        nint vulkan, SurfaceCreateInfo* info, void* allocator, ulong* surface);
}
