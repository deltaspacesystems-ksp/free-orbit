using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Kosmos.Interface;
using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

/// <summary>Co rysować; każda pozycja ma własną parę shaderów.</summary>
public enum Pipeline
{
    /// <summary>Mapa cieni, które chmury rzucają w dół.</summary>
    Shadow,

    /// <summary>Chmury, dym i powietrze, w niższej rozdzielczości.</summary>
    Volume,

    /// <summary>Wygładzenie ich poprzednimi klatkami.</summary>
    Smooth,

    /// <summary>Ciała, niebo, rakieta i płomień.</summary>
    Scene,

    /// <summary>Poświata wokół jasnych miejsc.</summary>
    Glow,

    /// <summary>Gotowy obraz: barwy dopasowane do ekranu.</summary>
    Screen,

    /// <summary>Łamana w przestrzeni.</summary>
    Line,

    /// <summary>Interfejs: napisy, przyciski i wskaźniki.</summary>
    Interface,
}

/// <summary>
/// Cienka warstwa na Vulkan 1.3. Na klatkę przypada jeden bufor ze sceną,
/// punktami linii, dymem i interfejsem, a na wywołanie rysowania do 128
/// bajtów danych.
/// </summary>
/// <example>
/// <code>
/// if (!renderer.Begin(width, height)) return;
/// renderer.Scene(scene, smoke, fleet, wake);
/// renderer.Line(points, color);
/// renderer.End();
/// </code>
/// </example>
public sealed unsafe partial class Renderer : IDisposable
{
    const int FrameCount = 2;           // klatki przygotowywane naraz
    const int PushSize = 128;           // tyle gwarantuje każda karta
    const int SceneSize = 16384;
    const int MaxLinePoints = 32768;
    const int LinesSize = MaxLinePoints * 16;
    const int SmokeSize = 8960;
    const int FleetSize = 3328;
    // Każda część zaczyna się od wielokrotności 256 B, tyle wolno wymagać
    // karcie.
    const int VerticesSize = 81_920 * Gui.VertexSize;
    const int MaxIndices = 245_760;
    const int IndicesSize = MaxIndices * 2;
    const int MaxGuiCommands = 256;
    const int LettersSize = Gui.AtlasSide * Gui.AtlasSide;

    // Bufor klatki to kolejne części; każda zaczyna się tam, gdzie kończy
    // się poprzednia.
    const int SmokeStart = SceneSize + LinesSize;
    const int FleetStart = SmokeStart + SmokeSize;
    const int VerticesStart = FleetStart + FleetSize;
    const int IndicesStart = VerticesStart + VerticesSize;
    const int WakeStart = IndicesStart + IndicesSize;
    const int ModelsStart = WakeStart + WakeFlow.Bytes;
    const int ClothStart = ModelsStart + ModelsSize;
    const int FrameSize = ClothStart + Chutes.Most * Chutes.Bytes;
    const ShaderStages AllStages =
        ShaderStages.Vertex | ShaderStages.Fragment;

    readonly nint instance, gpu, device, queue;
    readonly uint queueFamily;
    readonly ulong surface;
    readonly SurfaceFormat surfaceFormat;
    readonly ulong setLayout, setPool, pipelineLayout, commandPool;
    readonly ulong[] pipelines;
    readonly Frame[] frames;
    readonly Texture noiseVolume, wakeVolume, reliefMaps;
    Texture skyStars, milkyWay, cloudField, sitePlans;
    readonly ulong noiseSampler, screenSampler, timers;
    readonly float timerPeriod;

    // Atlas liter ImGui, wspólny dla klatek: litery tylko się do niego
    // dopisuje.
    readonly ulong lettersBuffer, lettersMemory;
    readonly nint letters;

    int frameIndex;
    int linePoints;
    Pipeline? boundPipeline;

    /// <summary>Szerokość obrazu w pikselach.</summary>
    public int Width { get; private set; }

    /// <summary>Wysokość obrazu w pikselach.</summary>
    public int Height { get; private set; }

    /// <summary>Uruchamia kartę graficzną.</summary>
    /// <param name="surfaceExtension">
    /// Rozszerzenie powierzchni dla danego systemu, na przykład
    /// VK_KHR_win32_surface.
    /// </param>
    /// <param name="createSurface">
    /// Tworzy powierzchnię okna dla podanej instancji Vulkana.
    /// </param>
    /// <exception cref="NotSupportedException">
    /// Komputer nie ma karty z Vulkanem 1.3.
    /// </exception>
    public Renderer(
        ReadOnlySpan<byte> surfaceExtension,
        Func<nint, ulong> createSurface)
    {
        instance = CreateInstance(surfaceExtension);
        surface = createSurface(instance);
        (gpu, queueFamily) = PickGpu();
        device = CreateDevice();
        queue = GetQueue();
        surfaceFormat = PickSurfaceFormat();

        setLayout = CreateSetLayout();
        setPool = CreateSetPool();
        commandPool = CreateCommandPool();
        frames = [CreateFrame(), CreateFrame()];
        (lettersBuffer, lettersMemory, letters) =
            CreateBuffer(LettersSize, BufferUsage.StorageBuffer);
        foreach (Frame frame in frames)
            AttachBuffer(
                frame.Set, LettersBinding, DescriptorType.StorageBuffer,
                lettersBuffer, 0, LettersSize);
        noiseSampler = CreateSampler(SamplerAddressMode.Repeat);
        screenSampler = CreateSampler(SamplerAddressMode.ClampToEdge);
        noiseVolume = UploadVolume(
            Noise.Volume(), Cube(Noise.Size), NoiseBinding, noiseSampler);
        wakeVolume = UploadVolume(
            new byte[WakeFlow.Bytes], WakeExtent, WakeBinding, screenSampler);
        reliefMaps = UploadRelief();
        noMap = CreateNoMap();
        timers = CreateTimers();
        timerPeriod = NanosecondsPerTick();

        pipelineLayout = CreatePipelineLayout();
        // Kolejność jak w enum Pipeline.
        pipelines =
        [
            CreatePass("shadow", LightFormat),
            CreatePass("volume", LightFormat, VolumeLayers),
            CreatePass("smooth", LightFormat, VolumeLayers),
            CreatePass("scene", LightFormat),
            CreatePass("glow", LightFormat),
            CreatePass("screen", surfaceFormat.format),
            CreateOverlay("line", PrimitiveTopology.TriangleStrip),
            CreateOverlay("gui", PrimitiveTopology.TriangleList),
        ];
        modelPipeline = CreateModelPipeline();
        modelShadowPipeline = CreateModelShadowPipeline();
        modelShadows = CreateModelShadows();
    }

    Frame CurrentFrame => frames[frameIndex];

    /// <summary>Zaczyna klatkę o podanym rozmiarze w pikselach.</summary>
    /// <returns>
    /// False, gdy nie ma po czym rysować, na przykład przy zminimalizowanym
    /// oknie. Wtedy nie wolno wołać <see cref="End"/>.
    /// </returns>
    public bool Begin(int width, int height)
    {
        if (!PrepareSwapchain(width, height) || !AcquireImage()) return false;
        ResizeModelShadows();
        ReadTimer();
        boundPipeline = null;
        linePoints = 0;

        AttachNewMaps();
        AttachPart();
        nint commands = CurrentFrame.Commands;
        BeginCommands(commands);
        ulong set = CurrentFrame.Set;
        vkCmdBindDescriptorSets(
            commands, 0, pipelineLayout, 0, 1, &set, 0, null);
        return true;
    }

    // Rysuje w lewym górnym rogu obrazów, w prostokącie o rozmiarze size.
    static void BeginRendering(
        nint commands, ReadOnlySpan<ulong> views, Extent2D size)
    {
        // Każdy przebieg zakrywa cały prostokąt, więc czyszczenie jest
        // zbędne.
        var colors = stackalloc RenderingAttachmentInfo[views.Length];
        for (int i = 0; i < views.Length; i++)
            colors[i] = new()
            {
                imageView   = views[i],
                imageLayout = ImageLayout.ColorAttachment,
                loadOp      = AttachmentLoadOp.DontCare,
                storeOp     = AttachmentStoreOp.Store,
            };
        BeginRendering(
            commands,
            new RenderingInfo
            {
                colorAttachmentCount = (uint)views.Length,
                pColorAttachments    = colors,
            },
            size);
    }

    static void BeginRendering(
        nint commands, RenderingInfo rendering, Extent2D size)
    {
        var area = new Rect2D { extent = size };
        (rendering.renderArea, rendering.layerCount) = (area, 1);
        var viewport = new Viewport
        {
            width    = size.width,
            height   = size.height,
            maxDepth = 1,
        };
        vkCmdBeginRendering(commands, &rendering);
        vkCmdSetViewport(commands, 0, 1, &viewport);
        vkCmdSetScissor(commands, 0, 1, &area);
    }

    /// <summary>
    /// Rysuje cały ekran na podstawie sceny. Wołać raz, przed liniami
    /// i interfejsem, które kładą się na wierzchu.
    /// </summary>
    /// <param name="scene">Układ taki jak Scene w common.glsl.</param>
    /// <param name="smoke">Układ taki jak Smoke w smoke.glsl.</param>
    /// <param name="fleet">Układ taki jak Fleet w rocketspace.glsl.</param>
    /// <param name="wake">
    /// Nowe <see cref="WakeFlow.Texels"/> albo nic, gdy są te same.
    /// </param>
    /// <param name="models">Części statków i budynki.</param>
    internal void Scene<T>(
        in T scene,
        ReadOnlySpan<Vector4> smoke,
        ReadOnlySpan<Vector4> fleet,
        ReadOnlySpan<byte> wake,
        ModelList models)
        where T : unmanaged
    {
        RequireFits<T>(SceneSize);
        *(T*)CurrentFrame.Mapped = scene;
        smoke.CopyTo(new(
            CurrentFrame.Mapped + SmokeStart, SmokeSize / sizeof(Vector4)));
        fleet.CopyTo(new(
            CurrentFrame.Mapped + FleetStart, FleetSize / sizeof(Vector4)));
        if (!wake.IsEmpty) RefreshWake(wake);
        StreamPart(models);
        WriteModels(models);
        DrawPasses(models);

        nint commands = CurrentFrame.Commands;
        StopTimer(commands);
        Transition(
            commands, CurrentImage.Image, ImageUse.Untouched, ImageUse.Drawn);
        BeginRendering(commands, [CurrentImage.View], Divided(1));
        Draw(Pipeline.Screen, passData, vertices: 3);
    }

    /// <summary>Łamana w przestrzeni, zasłaniana przez ciała.</summary>
    /// <param name="points">
    /// Punkty względem kamery w metrach; W to krycie punktu od 0 do 1.
    /// </param>
    /// <param name="color">Liniowy RGB i krycie całości.</param>
    /// <param name="width">Grubość, piksele.</param>
    public void Line(
        ReadOnlySpan<Vector4> points, Vector4 color, float width)
    {
        // Linie to ozdoba: nadmiar po prostu znika.
        if (points.Length < 2 || linePoints + points.Length > MaxLinePoints)
            return;
        void* lines = CurrentFrame.Mapped + SceneSize;
        points.CopyTo(new Span<Vector4>(lines, MaxLinePoints)[linePoints..]);
        var push = new LinePush
        {
            Color  = color,
            Screen = new(Width, Height),
            Width  = width,
        };
        Draw(
            Pipeline.Line, push, vertices: 4,
            (uint)points.Length - 1, (uint)linePoints);
        linePoints += points.Length;
    }

    // Układ jak blok Push w line.vert.
    struct LinePush
    {
        public Vector4 Color;
        public Vector2 Screen;
        public float Width;
    }

    /// <summary>
    /// Rysuje interfejs z ImGui, najwyżej raz na klatkę, na samym wierzchu.
    /// </summary>
    internal void Interface()
    {
        byte* mapped = CurrentFrame.Mapped;
        Span<GuiCommand> commands = stackalloc GuiCommand[MaxGuiCommands];
        int count = Gui.Draw(
            new(mapped + VerticesStart, VerticesSize),
            new(mapped + IndicesStart, MaxIndices),
            commands,
            new((void*)letters, LettersSize));
        foreach (ref readonly GuiCommand command in commands[..count])
        {
            if (!SetScissor(command.Clip)) continue;
            var push = new GuiPush
            {
                Command = command,
                Screen  = new(Width, Height),
            };
            Draw(Pipeline.Interface, push, command.Count);
        }
    }

    // Zwraca false, gdy z prostokąta nic nie widać.
    bool SetScissor(Vector4 clip)
    {
        int left = Math.Clamp((int)clip.X, 0, Width);
        int top = Math.Clamp((int)clip.Y, 0, Height);
        int right = Math.Clamp((int)clip.Z, 0, Width);
        int bottom = Math.Clamp((int)clip.W, 0, Height);
        if (right <= left || bottom <= top) return false;
        var area = new Rect2D
        {
            offset = new() { x = left, y = top },
            extent = new()
            {
                width  = (uint)(right - left),
                height = (uint)(bottom - top),
            },
        };
        vkCmdSetScissor(CurrentFrame.Commands, 0, 1, &area);
        return true;
    }

    // Układ jak blok Push w gui.glsl.
    struct GuiPush
    {
        public GuiCommand Command;
        public Vector2 Screen;
    }

    /// <summary>Jedno wywołanie rysowania.</summary>
    /// <param name="pipeline">Para shaderów.</param>
    /// <param name="push">
    /// Dane dla shaderów, do 128 bajtów, w układzie bloku Push.
    /// </param>
    /// <param name="vertices">Liczba wierzchołków.</param>
    /// <param name="instances">Ile razy je powtórzyć.</param>
    /// <param name="first">Numer pierwszego powtórzenia.</param>
    void Draw<T>(
        Pipeline pipeline,
        in T push,
        uint vertices,
        uint instances = 1,
        uint first = 0)
        where T : unmanaged
    {
        RequireFits<T>(PushSize);
        nint commands = CurrentFrame.Commands;
        if (boundPipeline != pipeline)
            vkCmdBindPipeline(commands, 0, pipelines[(int)pipeline]);
        boundPipeline = pipeline;
        fixed (T* data = &push)
            vkCmdPushConstants(
                commands, pipelineLayout, AllStages,
                0, (uint)sizeof(T), data);
        vkCmdDraw(commands, vertices, instances, 0, first);
    }

    static void RequireFits<T>(int limit) where T : unmanaged
    {
        if (sizeof(T) > limit)
            throw new ArgumentException(
                $"{typeof(T).Name} has {sizeof(T)} B, the limit is {limit}");
    }

    /// <summary>Kończy klatkę i pokazuje ją na ekranie.</summary>
    public void End()
    {
        nint commands = CurrentFrame.Commands;
        vkCmdEndRendering(commands);
        bool capturing = captureFile != null;
        if (capturing) CopyForCapture(commands);
        Transition(
            commands, CurrentImage.Image,
            capturing ? ImageUse.Copied : ImageUse.Drawn, ImageUse.Shown);
        Check(vkEndCommandBuffer(commands));
        Submit(commands);
        if (capturing) WriteCapture();
        Present();
        frameIndex = (frameIndex + 1) % FrameCount;
    }

    void Submit(nint commands)
    {
        ulong imageReady = CurrentFrame.ImageReady;
        ulong rendered = CurrentImage.Rendered;
        // Wcześniejsze przebiegi niczego nie kopiują, więc nie czekają na
        // okno razem z ostatnim i nie psują pomiaru czasu.
        PipelineStages waitStage = PipelineStages.Transfer;
        var submit = new SubmitInfo
        {
            waitSemaphoreCount   = 1,
            pWaitSemaphores      = &imageReady,
            pWaitDstStageMask    = &waitStage,
            commandBufferCount   = 1,
            pCommandBuffers      = &commands,
            signalSemaphoreCount = 1,
            pSignalSemaphores    = &rendered,
        };
        Check(vkQueueSubmit(queue, 1, &submit, CurrentFrame.Finished));
    }

    /// <summary>Zwalnia kartę graficzną i powierzchnię okna.</summary>
    public void Dispose()
    {
        vkDeviceWaitIdle(device);
        DestroySwapchain();
        DestroyTargets();
        DestroyPart();
        DestroyModels();
        vkDestroySampler(device, noiseSampler, null);
        vkDestroySampler(device, screenSampler, null);
        vkDestroyQueryPool(device, timers, null);
        foreach (ulong pipeline in pipelines)
            vkDestroyPipeline(device, pipeline, null);
        vkDestroyPipelineLayout(device, pipelineLayout, null);
        Destroy(noiseVolume);
        Destroy(cloudField);
        Destroy(sitePlans);
        Destroy(reliefMaps);
        Destroy(skyStars);
        Destroy(milkyWay);
        Destroy(wakeVolume);
        DestroyMaps();
        foreach (Frame frame in frames) Destroy(frame);
        vkDestroyBuffer(device, lettersBuffer, null);
        vkFreeMemory(device, lettersMemory, null);
        vkDestroyCommandPool(device, commandPool, null);
        vkDestroyDescriptorPool(device, setPool, null);
        vkDestroyDescriptorSetLayout(device, setLayout, null);
        vkDestroyDevice(device, null);
        vkDestroySurfaceKHR(instance, surface, null);
        vkDestroyInstance(instance, null);
    }

    static void Check(
        Result result,
        [CallerArgumentExpression(nameof(result))] string call = "")
    {
        if (result != Result.Success)
            throw new InvalidOperationException(
                $"Vulkan: error {result} in {call}");
    }
}
