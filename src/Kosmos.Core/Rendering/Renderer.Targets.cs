using System.Numerics;
using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

// Obrazy pośrednie: klatka powstaje w kilku przebiegach, a każdy czyta to,
// co narysowały poprzednie.
public sealed unsafe partial class Renderer
{
    const Format LightFormat = Format.R16G16B16A16Sfloat;

    // Światło bliskie, światło dalekie i przezroczystość, patrz volume.frag.
    const int VolumeLayers = 3;

    const int GlowDivisor = 8;

    // Większe okno ma chmury najwyżej w połowie rozdzielczości, bo pamięci
    // karty też trzeba pilnować.
    const int MaxFineVolume = 2600 * 1200;

    int VolumeDivisor => Width * Height <= MaxFineVolume ? 1 : 2;

    const int ShadowSize = 512;

    readonly record struct Target(
        ulong Image, ulong Memory, ulong View, Extent2D Size);

    // Dane przebiegu, jak blok Pass w pass.glsl.
    struct PassData
    {
        public Vector2 VolumeUsed;
        public Vector2 PreviousUsed;
        public Vector2 SceneUsed;
        public Vector2 SmoothUsed;
        public float History;
        public int FrameNumber;
        public int Step;
        public float Dazzle;
    }

    /// <summary>
    /// Siła blasku gwiazdy w obiektywie, 0 do 1; mapa go przygasza.
    /// </summary>
    public float Dazzle
    {
        get => passData.Dazzle;
        set => passData.Dazzle = value;
    }

    readonly ResolutionControl resolution = new();
    Target[] shadow = [];
    Target[] volume = [];
    Target[][] smoothed = [];       // na zmianę: ta klatka i poprzednia
    Target[] scene = [];
    Target[] glow = [];
    PassData passData;

    /// <summary>
    /// Ułamek rozdzielczości okna, w którym powstaje obraz; dobiera się sam.
    /// Chmury i powietrze są najdroższe, więc na słabej karcie to one tracą
    /// ostrość pierwsze, a grunt i rakieta mniej.
    /// </summary>
    public float Scale => MathF.Min(MathF.Sqrt(resolution.Scale), 1);

    /// <summary>
    /// Ile razy dokładniej niż na przeciętnej karcie liczyć chmury, 0.35
    /// do 2.
    /// </summary>
    public float Detail =>
        MathF.Max(resolution.Scale, 1) * resolution.Effort;

    /// <summary>Czas pracy karty nad klatką, ms.</summary>
    public float GpuMilliseconds => resolution.Milliseconds;

    /// <summary>
    /// Zaczyna obraz od nowa. Wołać po przeskoku kamery, inaczej przez chwilę
    /// widać ślad poprzedniego widoku.
    /// </summary>
    public void ForgetPast() => passData.History = 0;

    IEnumerable<Target> AllTargets =>
        [.. shadow, .. volume, .. smoothed.SelectMany(layers => layers),
            .. scene, .. glow, .. modelImages];

    void RecreateTargets()
    {
        DestroyTargets();
        Extent2D air = Divided(VolumeDivisor), eighth = Divided(GlowDivisor);
        shadow = CreateTargets(
            1, new() { width = ShadowSize, height = ShadowSize });
        volume = CreateTargets(VolumeLayers, air);
        smoothed =
        [
            CreateTargets(VolumeLayers, air),
            CreateTargets(VolumeLayers, air),
        ];
        scene = CreateTargets(1, Divided(1));
        glow = CreateTargets(2, eighth);
        CreateModelTargets();
        for (int i = 0; i < FrameCount; i++) AttachTargets(i);
        MakeReadable(AllTargets);
        ForgetPast();
    }

    void DestroyTargets() =>
        Destroy([.. AllTargets, .. modelSamples, .. modelDepth]);

    void Destroy(IEnumerable<Target> targets)
    {
        foreach (Target target in targets)
        {
            vkDestroyImageView(device, target.View, null);
            vkDestroyImage(device, target.Image, null);
            vkFreeMemory(device, target.Memory, null);
        }
    }

    Extent2D Divided(int divisor) => new()
    {
        width  = (uint)((Width + divisor - 1) / divisor),
        height = (uint)((Height + divisor - 1) / divisor),
    };

    Target[] CreateTargets(int count, Extent2D size) =>
        [
            .. Enumerable.Range(0, count).Select(_ => CreateTarget(
                size, LightFormat,
                ImageUsage.ColorAttachment | ImageUsage.Sampled)),
        ];

    Target CreateTarget(
        Extent2D size, Format format, ImageUsage usage, uint samples = 1)
    {
        var info = new ImageCreateInfo
        {
            imageType   = ImageType.Type2D,
            format      = format,
            extent      = new()
            {
                width  = size.width,
                height = size.height,
                depth  = 1,
            },
            mipLevels   = 1,
            arrayLayers = 1,
            samples     = samples,
            usage       = usage,
        };
        ulong image;
        Check(vkCreateImage(device, &info, null, &image));
        ulong memory = AllocateFor(image);
        return new(
            image,
            memory,
            CreateView(image, ImageViewType.Type2D, format),
            size);
    }

    // Shadery widzą też obrazy, których akurat nie czytają, więc od początku
    // wszystkie muszą być w stanie do czytania.
    void MakeReadable(
        IEnumerable<Target> targets, ImageAspect aspect = ImageAspect.Color)
    {
        nint commands = frames[0].Commands;
        BeginCommands(commands);
        foreach (Target target in targets)
            Transition(
                commands, target.Image, ImageUse.Created, ImageUse.Sampled,
                aspect);
        SubmitAndWait(commands);
    }

    // Klatka i pisze do smoothed[i], a czyta to, co zapisała poprzednia.
    void AttachTargets(int i)
    {
        ulong set = frames[i].Set;
        Attach(set, VolumeBinding, volume);
        Attach(set, HistoryBinding, smoothed[1 - i]);
        Attach(set, SmoothedBinding, smoothed[i]);
        Attach(set, SceneColorBinding, scene);
        Attach(set, GlowBinding, glow);
        Attach(set, ShadowBinding, shadow);
        Attach(set, ModelImagesBinding, modelImages);
    }

    void Attach(ulong set, uint binding, Target[] targets)
    {
        var images = stackalloc DescriptorImageInfo[targets.Length];
        for (int i = 0; i < targets.Length; i++)
            images[i] = new()
            {
                sampler     = screenSampler,
                imageView   = targets[i].View,
                imageLayout = ImageLayout.ShaderReadOnly,
            };
        var write = new WriteDescriptorSet
        {
            dstSet          = set,
            dstBinding      = binding,
            descriptorCount = (uint)targets.Length,
            descriptorType  = DescriptorType.CombinedImageSampler,
            pImageInfo      = images,
        };
        vkUpdateDescriptorSets(device, 1, &write, 0, null);
    }

    void DrawPasses(ModelList models)
    {
        Extent2D volumeArea = Scaled(
            volume[0].Size,
            MathF.Min(resolution.Scale * VolumeDivisor / 2, 1));
        Extent2D sceneArea = Scaled(scene[0].Size, Scale);
        Extent2D smoothArea = Scaled(smoothed[0][0].Size, Scale);
        passData.PreviousUsed = passData.SmoothUsed;
        passData.SmoothUsed = Fraction(smoothArea, smoothed[0][0].Size);
        passData.VolumeUsed = Fraction(volumeArea, volume[0].Size);
        passData.SceneUsed = Fraction(sceneArea, scene[0].Size);

        // Dopiero tu, bo przesyłanie map nie mówi nic o tym, ile kosztuje
        // rysowanie, a psułoby obraz na czas wczytywania.
        nint commands = CurrentFrame.Commands;
        StartTimer(commands);
        Pass(Pipeline.Shadow, shadow, shadow[0].Size);
        EndStage(commands);
        Pass(Pipeline.Volume, volume, volumeArea);
        EndStage(commands);
        Pass(Pipeline.Smooth, smoothed[frameIndex], smoothArea);
        EndStage(commands);
        DrawModels(models, sceneArea);
        EndStage(commands);
        Pass(Pipeline.Scene, scene, sceneArea);
        EndStage(commands);
        // Zmniejszenie, a potem rozmycie w poziomie i w pionie.
        for (int step = 0; step < 3; step++)
        {
            passData.Step = step;
            Pass(Pipeline.Glow, [glow[step % 2]], glow[0].Size);
        }
        passData.FrameNumber++;
        passData.History = 1;
    }

    static Extent2D Scaled(Extent2D size, float scale) => new()
    {
        width  = Math.Max(1, (uint)(size.width * scale)),
        height = Math.Max(1, (uint)(size.height * scale)),
    };

    static Vector2 Fraction(Extent2D part, Extent2D whole) => new(
        (float)part.width / whole.width, (float)part.height / whole.height);

    void Pass(Pipeline pipeline, ReadOnlySpan<Target> targets, Extent2D area)
    {
        nint commands = CurrentFrame.Commands;
        var views = stackalloc ulong[targets.Length];
        for (int i = 0; i < targets.Length; i++)
        {
            views[i] = targets[i].View;
            Transition(
                commands, targets[i].Image,
                ImageUse.Overwritten, ImageUse.Drawn);
        }
        BeginRendering(
            commands, new ReadOnlySpan<ulong>(views, targets.Length), area);
        Draw(pipeline, passData, vertices: 3);
        vkCmdEndRendering(commands);
        foreach (Target target in targets)
            Transition(
                commands, target.Image, ImageUse.Drawn, ImageUse.Sampled);
    }
}
