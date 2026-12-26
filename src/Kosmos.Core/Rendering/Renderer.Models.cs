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

    readonly record struct ModelPart(
        uint FirstIndex, uint Indices, uint FirstVertex);

    readonly ulong modelPipeline, modelShadowPipeline;
    ulong vertexBuffer, vertexMemory, indexBuffer, indexMemory;
    ModelPart[] modelParts = [];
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
    /// Wgrywa modele na kartę. Wołać raz, przed pierwszą klatką; potem
    /// numer modelu to jego miejsce na tej liście.
    /// </summary>
    internal void LoadModels(IReadOnlyList<Model> models)
    {
        // Bufor nie może być pusty, nawet gdy modeli nie ma.
        var vertices = new byte[Math.Max(
            models.Sum(model => model.Vertices.Length), Model.VertexSize)];
        var indices = new uint[Math.Max(
            models.Sum(model => model.Indices.Length), 3)];
        modelParts = new ModelPart[models.Count];
        int vertex = 0, index = 0;
        for (int i = 0; i < models.Count; i++)
        {
            Model model = models[i];
            model.Vertices.CopyTo(vertices, vertex);
            // Numery od początku wspólnego bufora, bo karty Apple gubiły
            // przesunięcie podane dopiero przy rysowaniu.
            var first = (uint)(vertex / Model.VertexSize);
            for (int k = 0; k < model.Indices.Length; k++)
                indices[index + k] = first + model.Indices[k];
            modelParts[i] = new(
                (uint)index, (uint)model.Indices.Length, first);
            vertex += model.Vertices.Length;
            index += model.Indices.Length;
        }
        (vertexBuffer, vertexMemory) =
            UploadBuffer(vertices, BufferUsage.StorageBuffer);
        (indexBuffer, indexMemory) = UploadBuffer(
            MemoryMarshal.AsBytes(indices.AsSpan()),
            BufferUsage.IndexBuffer);
        foreach (Frame frame in frames)
            AttachBuffer(
                frame.Set, ModelVerticesBinding, DescriptorType.StorageBuffer,
                vertexBuffer, 0, vertices.Length);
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

    // Bufor w szybkiej pamięci karty.
    (ulong Buffer, ulong Memory) UploadBuffer(
        ReadOnlySpan<byte> data, BufferUsage usage)
    {
        var (source, sourceMemory, mapped) =
            CreateBuffer(data.Length, BufferUsage.TransferSource);
        data.CopyTo(new((void*)mapped, data.Length));
        var info = new BufferCreateInfo
        {
            size  = (ulong)data.Length,
            usage = usage | BufferUsage.TransferDestination,
        };
        ulong buffer;
        Check(vkCreateBuffer(device, &info, null, &buffer));
        MemoryRequirements needs;
        vkGetBufferMemoryRequirements(device, buffer, &needs);
        ulong memory = Allocate(needs, MemoryProperties.DeviceLocal);
        Check(vkBindBufferMemory(device, buffer, memory, 0));

        nint commands = frames[0].Commands;
        BeginCommands(commands);
        var copy = new BufferCopy { size = (ulong)data.Length };
        vkCmdCopyBuffer(commands, source, buffer, 1, &copy);
        SubmitAndWait(commands);
        vkDestroyBuffer(device, source, null);
        vkFreeMemory(device, sourceMemory, null);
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
        for (int i = 0; i < list.Entries.Count; i++)
            instances[i] = list.Entries[i].Instance;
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
            DrawEach(list, entry => entry.Shades((ShadowMap)i));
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
        DrawEach(list, entry => entry.Seen);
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

    // Sąsiednie jednakowe modele idą jednym wywołaniem.
    void DrawEach(ModelList list, Predicate<ModelList.Entry> wanted)
    {
        IReadOnlyList<ModelList.Entry> entries = list.Entries;
        for (int first = 0; first < entries.Count;)
        {
            int end = first + 1;
            if (wanted(entries[first]))
            {
                while (end < entries.Count && wanted(entries[end])
                    && entries[end].Model == entries[first].Model) end++;
                ModelPart part = modelParts[entries[first].Model];
                vkCmdDrawIndexed(
                    CurrentFrame.Commands, part.Indices, (uint)(end - first),
                    part.FirstIndex, 0, (uint)first);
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
