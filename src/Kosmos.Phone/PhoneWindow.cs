using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Kosmos.Desktop;
using Kosmos.Interface;
using Kosmos.Rendering;
using Kosmos.Sound;

namespace Kosmos.Phone;

/// <summary>
/// Ekran telefonu. Zdarzenia przychodzą z wątku iOS-a i czekają w kolejce,
/// aż odbierze je wątek gry w <see cref="ProcessEvents"/>.
/// </summary>
sealed unsafe class PhoneWindow : IWindow
{
    const int LongestParking = 2000;    // ms, potem iOS i tak zatrzyma grę

    [StructLayout(LayoutKind.Sequential)]
    struct MetalSurfaceCreateInfo
    {
        public uint sType;
        public nint pNext;
        public uint flags;
        public nint pLayer;
    }

    const uint MetalSurfaceStructure = 1000217000;

    readonly nint layer;
    readonly ConcurrentQueue<Action> events = new();
    readonly ManualResetEventSlim active = new(true), parked = new(false);
    volatile bool typing, closed;

    public PhoneWindow(nint layer, int width, int height)
    {
        this.layer = layer;
        (Width, Height) = (width, height);
        Touch = new(Input);
    }

    public int Width { get; private set; }
    public int Height { get; private set; }
    public int SideInset { get; private set; }
    public int IslandSide { get; private set; }
    public bool OthersPlay { get; private set; }
    public PlayerInput Input { get; } = new();
    public TouchPad Touch { get; }

    /// <summary>Czy gracz pisze w polu tekstowym.</summary>
    public bool Typing => typing;

    public Renderer CreateRenderer() =>
        new("VK_EXT_metal_surface"u8, CreateSurface);

    public ISpeaker OpenSpeaker() => new PhoneSpeaker();

    ulong CreateSurface(nint vulkan)
    {
        var info = new MetalSurfaceCreateInfo
        {
            sType  = MetalSurfaceStructure,
            pLayer = layer,
        };
        ulong surface;
        int result = vkCreateMetalSurfaceEXT(vulkan, &info, null, &surface);
        return result == 0
            ? surface
            : throw new InvalidOperationException(
                $"Vulkan: error {result} while creating the surface");
    }

    public void Resize(int width, int height, int inset, int island) =>
        events.Enqueue(() =>
            (Width, Height, SideInset, IslandSide) =
                (width, height, inset, island));

    public void Hear(bool others) =>
        events.Enqueue(() => OthersPlay = others);

    public void Report(long finger, TouchPhase phase, float x, float y) =>
        events.Enqueue(() => Touch.Touch(finger, phase, x, y));

    public void Type(char character) => events.Enqueue(() =>
    {
        if (character is not ('\b' or '\n'))
        {
            Input.Type(character);
            return;
        }
        Key key = character == '\b' ? Key.Backspace : Key.Enter;
        Input.Press(key);
        Input.Release(key);
    });

    public void SetActive(bool now)
    {
        if (now)
        {
            active.Set();
            return;
        }
        parked.Reset();
        active.Reset();
        if (!closed) parked.Wait(LongestParking);
    }

    public void Close() => closed = true;

    public bool ProcessEvents()
    {
        if (!active.IsSet)
        {
            Touch.Forget();
            parked.Set();
            active.Wait();
        }
        while (events.TryDequeue(out Action? happened)) happened();
        typing = TouchPad.Typing;
        return true;
    }

    public void Dispose()
    {
    }

    [DllImport("vulkan-1")]
    static extern int vkCreateMetalSurfaceEXT(
        nint instance, MetalSurfaceCreateInfo* info, void* allocator,
        ulong* surface);
}
