using System.Numerics;
using System.Runtime.InteropServices;
using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

// Siatki trójkątów: części statków i budynki. Rysują się osobno, z czterema
// próbkami na piksel, a przebieg Scene wkłada je między chmury i grunt.
public sealed unsafe partial class Renderer
{
    const Format ModelInfoFormat = Format.R16G16Sfloat;
    const Format DepthFormat = Format.D32Sfloat;
    const uint ModelSamples = 4;        // tyle umie każda karta
    const int ShadowMaps = 3;           // tyle co w enum ShadowMap

    // Nagłówek z kulami cieni, a za nim modele.
    const int ModelsHeader = 256;
    const int ModelsSize =
        ModelsHeader + ModelList.Most * ModelInstanceSize;
    const int ModelInstanceSize = 80;

    // Tyle zajmuje kosmodrom i kilka wielkich statków naraz, bajty.
    const int VertexRoom = 128 << 20, IndexRoom = 96 << 20;

    const PipelineStages ModelStages =
        PipelineStages.VertexInput | PipelineStages.VertexShader;
    const AccessFlags ModelReads =
        AccessFlags.IndexRead | AccessFlags.ShaderRead;

    // Oczka coraz prostszych wersji, części promienia modelu.
    static readonly float[] Coarseness = [1 / 300f, 1 / 80f, 1 / 20f];

    readonly record struct Triangles(uint First, uint Count);

    // Shapes[0] to pełna siatka, dalej coraz prostsze; null = nie ma go na
    // karcie.
    readonly record struct ModelPart(
        Triangles[]? Shapes, uint FirstVertex, float Radius)
    {
        // Najprostsza, w której zlane drobiazgi są mniejsze niż size, m.
        public Triangles ShapeFor(float size)
        {
            int level = 0;
            while (level < Coarseness.Length
                && Coarseness[level] * Radius < size) level++;
            return Shapes![level];
        }
    }

    readonly ulong modelPipeline, modelShadowPipeline;
    ulong vertexBuffer, vertexMemory, indexBuffer, indexMemory;
    IReadOnlyList<Model> allModels = [];
    ModelPart[] modelParts = [];
    int usedVertices, usedIndices;      // bajty zajęte od początku
    Target[] modelSamples = [];         // światło i opis, po 4 próbki
    Target[] modelImages = [];          // to samo uśrednione
    Target[] modelDepth = [];
    Target[] modelShadows;
    int shadowSize = 2048;

    /// <summary>
    /// Bok mapy cienia rakiet i budynków, punkty. Działa od następnej
    /// klatki.
    /// </summary>
    public int ModelShadowSize { get; set; } = 2048;

    // Tylko między klatkami: używa tego samego bufora poleceń co klatka,
    // więc w trakcie jej nagrywania by ją skasowało.
    void ResizeModelShadows()
    {
        if (ModelShadowSize == shadowSize) return;
        shadowSize = ModelShadowSize;
        Check(vkDeviceWaitIdle(device));
        Destroy(modelShadows);
        modelShadows = CreateModelShadows();
    }

    /// <summary>
    /// Podaje listę modeli. Na kartę trafiają dopiero, gdy pierwszy raz
    /// mają się pokazać; numer modelu to jego miejsce na tej liście.
    /// Wołać raz, przed pierwszą klatką.
    /// </summary>
    internal void LoadModels(IReadOnlyList<Model> models)
    {
        allModels = models;
        hasPartMaps = models.Any(model => model.Surface != null);
        modelParts = new ModelPart[models.Count];
        (vertexBuffer, vertexMemory) =
            CreateCardBuffer(VertexRoom, BufferUsage.StorageBuffer);
        (indexBuffer, indexMemory) =
            CreateCardBuffer(IndexRoom, BufferUsage.IndexBuffer);
        foreach (Frame frame in frames)
            AttachBuffer(
                frame.Set, ModelVerticesBinding, DescriptorType.StorageBuffer,
                vertexBuffer, 0, VertexRoom);
    }

    // Dosyła na kartę modele, których jeszcze tam nie ma.
    void BringModels(ModelList list)
    {
        int[] missing = MissingIn(list);
        if (missing.Length == 0) return;
        if (!Fits(missing))
        {
            // Najprościej zacząć od pustej karty: wraca to, co widać.
            modelParts.AsSpan().Clear();
            usedVertices = usedIndices = 0;
            missing = MissingIn(list);
        }
        while (!Fits(missing)) missing = missing[..^1];
        if (missing.Length > 0) Upload(missing);
    }

    int[] MissingIn(ModelList list) =>
    [
        .. list.Entries.Select(entry => entry.Model).Distinct()
            .Where(model => modelParts[model].Shapes == null),
    ];

    // Prostsze wersje razem zajmują najwyżej tyle co pełna.
    bool Fits(int[] models) =>
        usedVertices + models.Sum(i => (long)allModels[i].VertexBytes)
            <= VertexRoom
        && usedIndices + models.Sum(i => 8L * allModels[i].IndexCount)
            <= IndexRoom;

    // Siatka i jej prostsze wersje. Po dużym uproszczeniu kolejne i tak nic
    // nie dają, więc powtarza się poprzednia.
    static uint[][] ShapesOf(Model model)
    {
        var shapes = new uint[Coarseness.Length + 1][];
        shapes[0] = model.Indices;
        for (int i = 1; i < shapes.Length; i++)
        {
            uint[] before = shapes[i - 1];
            uint[] simple = before.Length < 600 ? before
                : model.Coarser(Coarseness[i - 1] * model.Radius);
            shapes[i] = simple.Length < before.Length / 2 ? simple : before;
        }
        return shapes;
    }

    void Upload(int[] models)
    {
        int vertexBytes = models.Sum(i => allModels[i].VertexBytes);
        // Rozpakowanie i upraszczanie trwa, a modele są od siebie niezależne.
        var shapes = new uint[models.Length][][];
        Parallel.For(
            0, models.Length, i => shapes[i] = ShapesOf(allModels[models[i]]));
        int indexBytes = 4 * shapes.Sum(
            each => each.Distinct().Sum(shape => shape.Length));
        var (source, memory, mapped) = CreateBuffer(
            vertexBytes + indexBytes, BufferUsage.TransferSource);
        var vertices = new Span<byte>((void*)mapped, vertexBytes);
        var indices = new Span<uint>(
            (byte*)mapped + vertexBytes, indexBytes / 4);
        int vertex = 0, index = 0;
        for (int k = 0; k < models.Length; k++)
        {
            Model model = allModels[models[k]];
            model.Vertices.CopyTo(vertices[vertex..]);
            // Numery od początku wspólnego bufora, bo karty Apple gubiły
            // przesunięcie podane dopiero przy rysowaniu.
            var first = (uint)((usedVertices + vertex) / Model.VertexSize);
            var parts = new Triangles[shapes[k].Length];
            for (int level = 0; level < parts.Length; level++)
            {
                uint[] shape = shapes[k][level];
                if (level > 0 && shape == shapes[k][level - 1])
                {
                    parts[level] = parts[level - 1];
                    continue;
                }
                for (int i = 0; i < shape.Length; i++)
                    indices[index + i] = first + shape[i];
                parts[level] = new(
                    (uint)(usedIndices / 4 + index), (uint)shape.Length);
                index += shape.Length;
            }
            modelParts[models[k]] = new(parts, first, model.Radius);
            vertex += model.VertexBytes;
            model.Forget();
        }

        nint commands = CurrentFrame.Commands;
        // Poprzednia klatka może jeszcze czytać stare.
        VertexBarrier(
            commands, ModelStages, ModelReads,
            PipelineStages.Transfer, AccessFlags.TransferWrite);
        var copy = new BufferCopy
        {
            dstOffset = (ulong)usedVertices, size = (ulong)vertexBytes,
        };
        vkCmdCopyBuffer(commands, source, vertexBuffer, 1, &copy);
        copy = new()
        {
            srcOffset = (ulong)vertexBytes,
            dstOffset = (ulong)usedIndices,
            size      = (ulong)indexBytes,
        };
        vkCmdCopyBuffer(commands, source, indexBuffer, 1, &copy);
        VertexBarrier(
            commands, PipelineStages.Transfer, AccessFlags.TransferWrite,
            ModelStages, ModelReads);
        usedVertices += vertexBytes;
        usedIndices += indexBytes;
        CurrentFrame.Finishing.Add((source, memory));
    }

    void DestroyModels()
    {
        vkDestroyPipeline(device, modelPipeline, null);
        vkDestroyPipeline(device, modelShadowPipeline, null);
        Destroy(modelShadows);
        vkDestroyBuffer(device, vertexBuffer, null);
        vkFreeMemory(device, vertexMemory, null);
        vkDestroyBuffer(device, indexBuffer, null);
        vkFreeMemory(device, indexMemory, null);
    }

    // Pusty bufor w szybkiej pamięci karty.
    (ulong Buffer, ulong Memory) CreateCardBuffer(int size, BufferUsage usage)
    {
        var info = new BufferCreateInfo
        {
            size  = (ulong)size,
            usage = usage | BufferUsage.TransferDestination,
        };
        ulong buffer;
        Check(vkCreateBuffer(device, &info, null, &buffer));
        MemoryRequirements needs;
        vkGetBufferMemoryRequirements(device, buffer, &needs);
        ulong memory = Allocate(needs, MemoryProperties.DeviceLocal);
        Check(vkBindBufferMemory(device, buffer, memory, 0));
        return (buffer, memory);
    }

    void CreateModelTargets()
    {
        Extent2D size = Divided(1);
        const ImageUsage drawn = ImageUsage.ColorAttachment;
        const ImageUsage thrown = ImageUsage.Transient;
        modelSamples =
        [
            CreateTarget(size, LightFormat, drawn | thrown, ModelSamples),
            CreateTarget(size, ModelInfoFormat, drawn | thrown, ModelSamples),
        ];
        modelDepth =
        [
            CreateTarget(
                size, DepthFormat, ImageUsage.DepthAttachment | thrown,
                ModelSamples),
        ];
        modelImages =
        [
            CreateTarget(size, LightFormat, drawn | ImageUsage.Sampled),
            CreateTarget(size, ModelInfoFormat, drawn | ImageUsage.Sampled),
        ];
    }

    Target[] CreateModelShadows()
    {
        var size = new Extent2D
        {
            width = (uint)shadowSize, height = (uint)shadowSize,
        };
        Target[] created =
        [
            .. Enumerable.Range(0, ShadowMaps).Select(_ => CreateTarget(
                size, DepthFormat,
                ImageUsage.DepthAttachment | ImageUsage.Sampled)),
        ];
        MakeReadable(created, ImageAspect.Depth);
        foreach (Frame frame in frames)
            Attach(frame.Set, ModelShadowBinding, created);
        return created;
    }

    void WriteModels(ModelList list)
    {
        byte* start = CurrentFrame.Mapped + ModelsStart;
        list.Shadows.CopyTo(new(start, ShadowMaps));
        var instances = new Span<ModelList.Instance>(
            start + ModelsHeader, ModelList.Most);
        int first = list.Entries.Count, end = 0;
        for (int i = 0; i < list.Entries.Count; i++)
        {
            ModelList.Entry entry = list.Entries[i];
            instances[i] = entry.Instance;
            if (entry.Model != boundPart) continue;
            first = Math.Min(first, i);
            end = i + 1;
        }
        var range = (int*)(start + ShadowMaps * sizeof(Vector4));
        range[0] = first;
        range[1] = end;
    }

    // Przepisuje na kartę wierzchołki tkaniny, zanim ktoś je narysuje.
    void Reshape(ModelList list)
    {
        if (list.Reshaped.Count == 0) return;
        nint commands = CurrentFrame.Commands;
        // Poprzednia klatka może jeszcze czytać stare.
        VertexBarrier(
            commands, PipelineStages.VertexShader, AccessFlags.ShaderRead,
            PipelineStages.Transfer, AccessFlags.TransferWrite);
        int at = ClothStart;
        foreach (var (model, vertices) in list.Reshaped)
        {
            // Nie zmieściła się na karcie.
            if (modelParts[model].Shapes == null) continue;
            vertices.CopyTo(
                new Span<byte>(CurrentFrame.Mapped + at, vertices.Length));
            var copy = new BufferCopy
            {
                srcOffset = (ulong)at,
                dstOffset = (ulong)modelParts[model].FirstVertex
                    * Model.VertexSize,
                size      = (ulong)vertices.Length,
            };
            vkCmdCopyBuffer(
                commands, CurrentFrame.Buffer, vertexBuffer, 1, &copy);
            at += vertices.Length;
        }
        VertexBarrier(
            commands, PipelineStages.Transfer, AccessFlags.TransferWrite,
            PipelineStages.VertexShader, AccessFlags.ShaderRead);
    }

    static void VertexBarrier(
        nint commands, PipelineStages from, AccessFlags written,
        PipelineStages to, AccessFlags read)
    {
        var barrier = new MemoryBarrier
        {
            srcAccessMask = written, dstAccessMask = read,
        };
        vkCmdPipelineBarrier(
            commands, from, to, 0, 1, &barrier, 0, null, 0, null);
    }

    void DrawModels(ModelList list, Extent2D area)
    {
        nint commands = CurrentFrame.Commands;
        BringModels(list);
        Reshape(list);
        vkCmdBindIndexBuffer(commands, indexBuffer, 0, indexType: 1);
        for (int i = 0; i < ShadowMaps; i++)
        {
            Transition(
                commands, modelShadows[i].Image, ImageUse.Overwritten,
                ImageUse.DepthDrawn);
            BeginModelShadow(commands, modelShadows[i]);
            passData.Step = i;
            BindForModels(modelShadowPipeline);
            float texel = 2 * list.Shadows[i].W / shadowSize;
            DrawEach(
                list, entry => entry.Shades((ShadowMap)i), _ => texel);
            vkCmdEndRendering(commands);
            Transition(
                commands, modelShadows[i].Image, ImageUse.DepthDrawn,
                ImageUse.Sampled);
        }

        foreach (Target target in modelSamples.Concat(modelImages))
            Transition(
                commands, target.Image, ImageUse.Overwritten, ImageUse.Drawn);
        Transition(
            commands, modelDepth[0].Image, ImageUse.Overwritten,
            ImageUse.DepthDrawn);
        BeginModels(commands, area);
        BindForModels(modelPipeline);
        DrawEach(list, entry => entry.Seen, entry => entry.Pixel / Scale);
        vkCmdEndRendering(commands);
        foreach (Target target in modelImages)
            Transition(
                commands, target.Image, ImageUse.Drawn, ImageUse.Sampled);
    }

    void BindForModels(ulong pipeline)
    {
        nint commands = CurrentFrame.Commands;
        vkCmdBindPipeline(commands, 0, pipeline);
        boundPipeline = null;
        PassData data = passData;
        vkCmdPushConstants(
            commands, pipelineLayout, AllStages,
            0, (uint)sizeof(PassData), &data);
    }

    // Sąsiednie jednakowe modele idą jednym wywołaniem. smallest to
    // wielkość szczegółu, którego już nie widać, m.
    void DrawEach(
        ModelList list, Predicate<ModelList.Entry> wanted,
        Func<ModelList.Entry, float> smallest)
    {
        Triangles ShapeOf(ModelList.Entry entry) =>
            modelParts[entry.Model] is { Shapes: not null } part
                ? part.ShapeFor(smallest(entry) / entry.Instance.Scale)
                : default;

        IReadOnlyList<ModelList.Entry> entries = list.Entries;
        for (int first = 0; first < entries.Count;)
        {
            int end = first + 1;
            if (wanted(entries[first]))
            {
                Triangles shape = ShapeOf(entries[first]);
                while (end < entries.Count && wanted(entries[end])
                    && ShapeOf(entries[end]) == shape) end++;
                if (shape.Count > 0) vkCmdDrawIndexed(
                    CurrentFrame.Commands, shape.Count, (uint)(end - first),
                    shape.First, 0, (uint)first);
            }
            first = end;
        }
    }

    static void BeginModelShadow(nint commands, in Target target)
    {
        var depth = new RenderingAttachmentInfo
        {
            imageView   = target.View,
            imageLayout = ImageLayout.DepthAttachment,
            loadOp      = AttachmentLoadOp.Clear,
            storeOp     = AttachmentStoreOp.Store,
            clearR      = 1,            // najdalej od gwiazdy
        };
        BeginRendering(
            commands, new RenderingInfo { pDepthAttachment = &depth },
            target.Size);
    }

    void BeginModels(nint commands, Extent2D area)
    {
        var colors = stackalloc RenderingAttachmentInfo[modelImages.Length];
        for (int i = 0; i < modelImages.Length; i++)
            colors[i] = new()
            {
                imageView          = modelSamples[i].View,
                imageLayout        = ImageLayout.ColorAttachment,
                resolveMode        = ResolveMode.Average,
                resolveImageView   = modelImages[i].View,
                resolveImageLayout = ImageLayout.ColorAttachment,
                loadOp             = AttachmentLoadOp.Clear,
                storeOp            = AttachmentStoreOp.DontCare,
            };
        // Głębia jest odwrócona: 0 to nieskończoność, 1 to tuż przed kamerą.
        var depth = new RenderingAttachmentInfo
        {
            imageView   = modelDepth[0].View,
            imageLayout = ImageLayout.DepthAttachment,
            loadOp      = AttachmentLoadOp.Clear,
            storeOp     = AttachmentStoreOp.DontCare,
        };
        BeginRendering(
            commands,
            new RenderingInfo
            {
                colorAttachmentCount = (uint)modelImages.Length,
                pColorAttachments    = colors,
                pDepthAttachment     = &depth,
            },
            area);
    }

    ulong CreateModelPipeline()
    {
        var formats = stackalloc Format[] { LightFormat, ModelInfoFormat };
        return CreateModelPipeline(
            ["model.vert", "model.frag"], formats, 2, ModelSamples,
            CompareOp.GreaterOrEqual);
    }

    ulong CreateModelShadowPipeline() => CreateModelPipeline(
        ["modelshadow.vert"], null, 0, 1, CompareOp.LessOrEqual);

    ulong CreateModelPipeline(
        string[] shaders, Format* formats, int outputs,
        uint samples, CompareOp nearer)
    {
        var modules = shaders.Select(file => LoadShader($"{file}.spv"))
            .ToArray();
        ulong created;
        fixed (byte* main = "main"u8)
        {
            var stages =
                stackalloc PipelineShaderStageCreateInfo[modules.Length];
            for (int i = 0; i < modules.Length; i++)
                stages[i] = new()
                {
                    stage  = i == 0
                        ? ShaderStages.Vertex : ShaderStages.Fragment,
                    module = modules[i],
                    pName  = main,
                };
            created = CreatePipeline(
                stages, modules.Length, PrimitiveTopology.TriangleList,
                formats, outputs, blend: false, samples, nearer);
        }
        foreach (ulong module in modules)
            vkDestroyShaderModule(device, module, null);
        return created;
    }
}
