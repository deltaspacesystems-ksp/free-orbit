using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

// Pamięć karty: bufory klatek, tekstura szumu i ich podpięcie do shaderów.
public sealed unsafe partial class Renderer
{
    // Numery jak w shaderach: layout(binding = ...).
    const uint SceneBinding = 0, LinesBinding = 1, NoiseBinding = 2;
    const uint SmokeBinding = 3;
    const uint VolumeBinding = 4, HistoryBinding = 5, SmoothedBinding = 6;
    const uint SceneColorBinding = 7, GlowBinding = 8, ShadowBinding = 9;
    const uint VerticesBinding = 13, IndicesBinding = 14;
    const uint FleetBinding = 15, LettersBinding = 16, WakeBinding = 18;
    const uint ModelVerticesBinding = 19, ModelsBinding = 20;
    const uint ModelImagesBinding = 21, ModelShadowBinding = 22;
    const uint ReliefBinding = 23;
    const uint StarsBinding = 24;
    const uint MilkyWayBinding = 25;
    const uint CloudFieldBinding = 26;
    const uint PlansBinding = 27, PartBinding = 28;

    const uint LinearMipmaps = 1;

    static ImageSubresourceRange Whole(ImageAspect aspect) => new()
    {
        aspectMask = aspect,
        levelCount = uint.MaxValue,         // wszystkie, ile ich jest
        layerCount = uint.MaxValue,
    };

    // Wszystko, co należy do jednej klatki w przygotowaniu.
    sealed class Frame
    {
        public required nint Commands { get; init; }
        public required ulong ImageReady { get; init; }     // semafor
        public required ulong Finished { get; init; }       // fence
        public required ulong Buffer { get; init; }
        public required ulong Memory { get; init; }
        public required ulong Set { get; init; }

        /// <summary>Pamięć bufora, od sceny do interfejsu.</summary>
        public required byte* Mapped { get; init; }

        /// <summary>Czy karta zmierzyła już tę klatkę.</summary>
        public bool Timed { get; set; }

        /// <summary>Bufory, z których ta klatka jeszcze kopiuje.</summary>
        public List<(ulong Buffer, ulong Memory)> Finishing { get; } = [];
    }

    readonly record struct Texture(ulong Image, ulong Memory, ulong View);

    // Do czego obraz służy przed zmianą i po niej.
    readonly record struct ImageUse(
        ImageLayout Layout, PipelineStages Stage, AccessFlags Access)
    {
        public static readonly ImageUse DepthDrawn = new(
            ImageLayout.DepthAttachment,
            PipelineStages.DepthTests,
            AccessFlags.DepthAttachmentWrite);

        // Na obraz okna czeka dopiero etap Transfer, patrz Submit.
        public static readonly ImageUse Untouched = new(
            ImageLayout.Undefined,
            PipelineStages.Transfer,
            AccessFlags.None);

        // Poprzednia treść jest zbędna, ale mogła być jeszcze czytana.
        public static readonly ImageUse Overwritten = new(
            ImageLayout.Undefined,
            PipelineStages.FragmentShader,
            AccessFlags.None);

        public static readonly ImageUse Drawn = new(
            ImageLayout.ColorAttachment,
            PipelineStages.ColorAttachmentOutput,
            AccessFlags.ColorAttachmentWrite);

        public static readonly ImageUse Shown = new(
            ImageLayout.PresentSource,
            PipelineStages.BottomOfPipe,
            AccessFlags.None);

        public static readonly ImageUse Copied = new(
            ImageLayout.TransferSource,
            PipelineStages.Transfer,
            AccessFlags.TransferRead);

        public static readonly ImageUse Created = new(
            ImageLayout.Undefined,
            PipelineStages.TopOfPipe,
            AccessFlags.None);

        public static readonly ImageUse Filled = new(
            ImageLayout.TransferDestination,
            PipelineStages.Transfer,
            AccessFlags.TransferWrite);

        public static readonly ImageUse Sampled = new(
            ImageLayout.ShaderReadOnly,
            PipelineStages.FragmentShader,
            AccessFlags.ShaderRead);
    }

    static void Transition(
        nint commands, ulong image, in ImageUse from, in ImageUse to,
        ImageAspect aspect = ImageAspect.Color)
    {
        var barrier = new ImageMemoryBarrier
        {
            srcAccessMask       = from.Access,
            dstAccessMask       = to.Access,
            oldLayout           = from.Layout,
            newLayout           = to.Layout,
            srcQueueFamilyIndex = uint.MaxValue,    // bez zmiany kolejki
            dstQueueFamilyIndex = uint.MaxValue,
            image               = image,
            subresourceRange    = Whole(
                from == ImageUse.DepthDrawn || to == ImageUse.DepthDrawn
                    ? ImageAspect.Depth : aspect),
        };
        vkCmdPipelineBarrier(
            commands, from.Stage, to.Stage,
            0, 0, null, 0, null, 1, &barrier);
    }

    static void BeginCommands(nint commands)
    {
        var info = new CommandBufferBeginInfo
        {
            flags = CommandBufferUsage.OneTimeSubmit,
        };
        Check(vkBeginCommandBuffer(commands, &info));
    }

    ulong CreateCommandPool()
    {
        var info = new CommandPoolCreateInfo
        {
            flags            = CommandPoolFlags.ResetCommandBuffer,
            queueFamilyIndex = queueFamily,
        };
        ulong created;
        Check(vkCreateCommandPool(device, &info, null, &created));
        return created;
    }

    Frame CreateFrame()
    {
        var (buffer, memory, mapped) = CreateBuffer(
            FrameSize,
            BufferUsage.UniformBuffer | BufferUsage.StorageBuffer
                | BufferUsage.TransferSource);
        return new()
        {
            Commands   = CreateCommands(),
            ImageReady = CreateSemaphore(),
            Finished   = CreateFence(),
            Buffer     = buffer,
            Memory     = memory,
            Set        = CreateFrameSet(buffer),
            Mapped     = (byte*)mapped,
        };
    }

    void ReleaseCopied(Frame frame)
    {
        foreach (var (buffer, memory) in frame.Finishing)
        {
            vkDestroyBuffer(device, buffer, null);
            vkFreeMemory(device, memory, null);
        }
        frame.Finishing.Clear();
    }

    void Destroy(Frame frame)
    {
        ReleaseCopied(frame);
        vkDestroySemaphore(device, frame.ImageReady, null);
        vkDestroyFence(device, frame.Finished, null);
        vkDestroyBuffer(device, frame.Buffer, null);
        vkFreeMemory(device, frame.Memory, null);
    }

    nint CreateCommands()
    {
        var info = new CommandBufferAllocateInfo
        {
            commandPool        = commandPool,
            commandBufferCount = 1,
        };
        nint created;
        Check(vkAllocateCommandBuffers(device, &info, &created));
        return created;
    }

    ulong CreateSemaphore()
    {
        var info = new SemaphoreCreateInfo();
        ulong created;
        Check(vkCreateSemaphore(device, &info, null, &created));
        return created;
    }

    // Od razu zapalony, bo pierwsza klatka nie ma na co czekać.
    ulong CreateFence()
    {
        var info = new FenceCreateInfo { flags = FenceFlags.Signaled };
        ulong created;
        Check(vkCreateFence(device, &info, null, &created));
        return created;
    }

    // Bufor w pamięci, do której pisze procesor.
    (ulong Buffer, ulong Memory, nint Mapped) CreateBuffer(
        int size, BufferUsage usage)
    {
        var info = new BufferCreateInfo { size = (ulong)size, usage = usage };
        ulong buffer;
        Check(vkCreateBuffer(device, &info, null, &buffer));
        MemoryRequirements needs;
        vkGetBufferMemoryRequirements(device, buffer, &needs);
        ulong memory = 0;
        try
        {
            memory = Allocate(needs,
                MemoryProperties.HostVisible | MemoryProperties.HostCoherent);
            Check(vkBindBufferMemory(device, buffer, memory, 0));
            void* mapped;
            Check(vkMapMemory(device, memory, 0, needs.size, 0, &mapped));
            return (buffer, memory, (nint)mapped);
        }
        catch
        {
            DestroyBuffer(buffer, memory);
            throw;
        }
    }

    // Pamięć karty dla obrazu, od razu z nim połączona.
    ulong AllocateFor(ulong image)
    {
        MemoryRequirements needs;
        vkGetImageMemoryRequirements(device, image, &needs);
        ulong memory = Allocate(needs, MemoryProperties.DeviceLocal);
        Result result = vkBindImageMemory(device, image, memory, 0);
        if (result != Result.Success) vkFreeMemory(device, memory, null);
        Check(result);
        return memory;
    }

    ulong Allocate(in MemoryRequirements needs, MemoryProperties wanted)
    {
        var info = new MemoryAllocateInfo
        {
            allocationSize  = needs.size,
            memoryTypeIndex = FindMemoryType(needs.memoryTypeBits, wanted),
        };
        ulong created;
        Check(vkAllocateMemory(device, &info, null, &created));
        return created;
    }

    uint FindMemoryType(uint allowedBits, MemoryProperties wanted)
    {
        // VkPhysicalDeviceMemoryProperties: liczba rodzajów, potem dla
        // każdego para uint: cechy i numer sterty.
        uint* properties = stackalloc uint[130];
        vkGetPhysicalDeviceMemoryProperties(gpu, properties);
        for (int type = 0; type < properties[0]; type++)
        {
            var available = (MemoryProperties)properties[1 + 2 * type];
            bool allowed = (allowedBits >> type & 1) != 0;
            if (allowed && available.HasFlag(wanted)) return (uint)type;
        }
        throw new NotSupportedException(
            "The graphics card lacks the needed kind of memory.");
    }

    ulong CreateSetLayout()
    {
        static DescriptorSetLayoutBinding Binding(
            uint number, DescriptorType type, uint count = 1) => new()
        {
            binding         = number,
            descriptorType  = type,
            descriptorCount = count,
            stageFlags      = AllStages,
        };
        const DescriptorType image = DescriptorType.CombinedImageSampler;

        DescriptorSetLayoutBinding[] bindings =
        [
            Binding(SceneBinding, DescriptorType.UniformBuffer),
            Binding(LinesBinding, DescriptorType.StorageBuffer),
            Binding(NoiseBinding, image),
            Binding(ReliefBinding, image),
            Binding(StarsBinding, image),
            Binding(MilkyWayBinding, image),
            Binding(WakeBinding, image),
            Binding(CloudFieldBinding, image),
            Binding(PlansBinding, image),
            Binding(PartBinding, image),
            Binding(SmokeBinding, DescriptorType.StorageBuffer),
            Binding(VolumeBinding, image, VolumeLayers),
            Binding(HistoryBinding, image, VolumeLayers),
            Binding(SmoothedBinding, image, VolumeLayers),
            Binding(SceneColorBinding, image),
            Binding(GlowBinding, image, 2),
            Binding(ShadowBinding, image),
            Binding(ColorMapsBinding, image, Content.MaxMapped),
            Binding(HeightMapsBinding, image, Content.MaxMapped),
            Binding(LightMapsBinding, image, Content.MaxMapped),
            Binding(CloudMapsBinding, image, Content.MaxMapped),
            Binding(VerticesBinding, DescriptorType.StorageBuffer),
            Binding(IndicesBinding, DescriptorType.StorageBuffer),
            Binding(FleetBinding, DescriptorType.StorageBuffer),
            Binding(LettersBinding, DescriptorType.StorageBuffer),
            Binding(ModelVerticesBinding, DescriptorType.StorageBuffer),
            Binding(ModelsBinding, DescriptorType.StorageBuffer),
            Binding(ModelImagesBinding, image, 2),
            Binding(ModelShadowBinding, image, ShadowMaps),
        ];
        fixed (DescriptorSetLayoutBinding* first = bindings)
        {
            var info = new DescriptorSetLayoutCreateInfo
            {
                bindingCount = (uint)bindings.Length,
                pBindings    = first,
            };
            ulong created;
            Check(vkCreateDescriptorSetLayout(device, &info, null, &created));
            return created;
        }
    }

    ulong CreateSetPool()
    {
        static DescriptorPoolSize PerFrame(DescriptorType type, uint count) =>
            new() { type = type, descriptorCount = count * FrameCount };

        var sizes = stackalloc DescriptorPoolSize[]
        {
            PerFrame(DescriptorType.UniformBuffer, 1),
            PerFrame(DescriptorType.StorageBuffer, 8),
            PerFrame(
                DescriptorType.CombinedImageSampler,
                3 * VolumeLayers + 14 + ShadowMaps + 4 * Content.MaxMapped),
        };
        var info = new DescriptorPoolCreateInfo
        {
            maxSets       = FrameCount,
            poolSizeCount = 3,
            pPoolSizes    = sizes,
        };
        ulong created;
        Check(vkCreateDescriptorPool(device, &info, null, &created));
        return created;
    }

    ulong CreateFrameSet(ulong buffer)
    {
        ulong layout = setLayout;
        var info = new DescriptorSetAllocateInfo
        {
            descriptorPool     = setPool,
            descriptorSetCount = 1,
            pSetLayouts        = &layout,
        };
        ulong set;
        Check(vkAllocateDescriptorSets(device, &info, &set));

        AttachBuffer(
            set, SceneBinding, DescriptorType.UniformBuffer,
            buffer, 0, SceneSize);
        AttachBuffer(
            set, LinesBinding, DescriptorType.StorageBuffer,
            buffer, SceneSize, LinesSize);
        AttachBuffer(
            set, SmokeBinding, DescriptorType.StorageBuffer,
            buffer, SmokeStart, SmokeSize);
        AttachBuffer(
            set, VerticesBinding, DescriptorType.StorageBuffer,
            buffer, VerticesStart, VerticesSize);
        AttachBuffer(
            set, IndicesBinding, DescriptorType.StorageBuffer,
            buffer, IndicesStart, IndicesSize);
        AttachBuffer(
            set, FleetBinding, DescriptorType.StorageBuffer,
            buffer, FleetStart, FleetSize);
        AttachBuffer(
            set, ModelsBinding, DescriptorType.StorageBuffer,
            buffer, ModelsStart, ModelsSize);
        return set;
    }

    void AttachBuffer(
        ulong set,
        uint binding,
        DescriptorType type,
        ulong buffer,
        int start,
        int size)
    {
        var part = new DescriptorBufferInfo
        {
            buffer = buffer,
            offset = (ulong)start,
            range  = (ulong)size,
        };
        var write = new WriteDescriptorSet
        {
            dstSet          = set,
            dstBinding      = binding,
            descriptorCount = 1,
            descriptorType  = type,
            pBufferInfo     = &part,
        };
        vkUpdateDescriptorSets(device, 1, &write, 0, null);
    }

    static readonly Extent3D WakeExtent = new()
    {
        width  = WakeFlow.Wide,
        height = WakeFlow.High,
        depth  = WakeFlow.Deep,
    };

    static Extent3D Cube(int size) => new()
    {
        width  = (uint)size,
        height = (uint)size,
        depth  = (uint)size,
    };

    // Wgrywa nowy krok symulacji śladu w poleceniach tej klatki.
    void RefreshWake(ReadOnlySpan<byte> texels)
    {
        texels.CopyTo(
            new(CurrentFrame.Mapped + WakeStart, WakeFlow.Bytes));
        var copy = new BufferImageCopy
        {
            bufferOffset     = WakeStart,
            imageSubresource =
            {
                aspectMask = ImageAspect.Color,
                layerCount = 1,
            },
            imageExtent      = WakeExtent,
        };
        nint commands = CurrentFrame.Commands;
        ulong image = wakeVolume.Image;
        Transition(commands, image, ImageUse.Sampled, ImageUse.Filled);
        vkCmdCopyBufferToImage(
            commands, CurrentFrame.Buffer, image,
            ImageLayout.TransferDestination, 1, &copy);
        Transition(commands, image, ImageUse.Filled, ImageUse.Sampled);
    }

    // Bryła, cztery bajty na punkt.
    Texture UploadVolume(
        byte[] texels, Extent3D extent, uint binding, ulong sampler)
    {
        ulong image = CreateVolumeImage(extent);
        ulong memory = AllocateFor(image);
        Fill(image, texels, [new()
        {
            imageSubresource =
            {
                aspectMask = ImageAspect.Color,
                layerCount = 1,
            },
            imageExtent      = extent,
        }]);

        ulong view =
            CreateView(image, ImageViewType.Type3D, Format.R8G8B8A8Unorm);
        foreach (Frame frame in frames)
            AttachVolume(frame.Set, binding, view, sampler);
        return new(image, memory, view);
    }

    /// <summary>Wysyła niebo na kartę; raz, przed pierwszym obrazem.
    /// </summary>
    /// <param name="stars">Gwiazdy z <see cref="StarMap.Read"/>.</param>
    /// <param name="image">Droga Mleczna, jak wyżej.</param>
    public void LoadSky(byte[] stars, byte[] image)
    {
        skyStars = UploadPlain(
            stars, StarMap.Cells, StarMap.Layers, Format.R16G16B16A16Unorm,
            StarsBinding);
        milkyWay = UploadPlain(
            image, StarMap.ImageSize, 1, Format.R8G8B8A8Unorm,
            MilkyWayBinding);
    }

    /// <summary>Wysyła kształty chmur; raz, przed pierwszym obrazem.
    /// </summary>
    /// <param name="texels">Punkty z <see cref="CloudField.Read"/>.</param>
    public void LoadClouds(byte[] texels) =>
        cloudField = UploadVolume(
            texels,
            new()
            {
                width  = CloudField.Side,
                height = CloudField.Side,
                depth  = CloudField.High,
            },
            CloudFieldBinding, noiseSampler);

    /// <summary>Wysyła plany gruntu; raz, przed pierwszym obrazem.
    /// </summary>
    /// <param name="plans">Plany z <see cref="SitePlan.Read"/>.</param>
    public void LoadPlans(byte[][] plans) =>
        sitePlans = plans.Length == 0
            ? UploadPlain(
                new byte[4], 1, 1, Format.R8G8B8A8Srgb, PlansBinding,
                array: true)
            : UploadPlain(
                [.. plans.SelectMany(plan => plan)], SitePlan.Side,
                plans.Length, Format.R8G8B8A8Srgb, PlansBinding,
                SitePlan.Levels, array: true);

    // Kwadratowy obraz; kilka warstw albo array daje tablicę. Każda warstwa
    // to kolejne, coraz mniejsze poziomy.
    Texture UploadPlain(
        byte[] texels, int side, int layers, Format format, uint binding,
        int levels = 1, bool array = false)
    {
        var extent = new Extent3D
        {
            width = (uint)side, height = (uint)side, depth = 1,
        };
        var info = new ImageCreateInfo
        {
            imageType   = ImageType.Type2D,
            format      = format,
            extent      = extent,
            mipLevels   = (uint)levels,
            arrayLayers = (uint)layers,
            samples     = 1,
            usage       = ImageUsage.TransferDestination | ImageUsage.Sampled,
        };
        ulong image;
        Check(vkCreateImage(device, &info, null, &image));
        ulong memory = AllocateFor(image);
        Fill(image, texels, CopiesOf(texels.Length, side, layers, levels));
        ulong view = CreateView(
            image,
            layers > 1 || array ? ImageViewType.Type2DArray : ImageViewType.Type2D,
            format);
        foreach (Frame frame in frames)
            AttachVolume(frame.Set, binding, view, screenSampler);
        return new(image, memory, view);
    }

    static BufferImageCopy[] CopiesOf(
        int bytes, int side, int layers, int levels)
    {
        int points = Enumerable.Range(0, levels)
            .Sum(level => (side >> level) * (side >> level));
        int pointSize = bytes / layers / points;
        var copies = new BufferImageCopy[layers * levels];
        ulong offset = 0;
        for (int i = 0; i < copies.Length; i++)
        {
            uint size = (uint)(side >> (i % levels));
            copies[i] = new()
            {
                bufferOffset     = offset,
                imageSubresource =
                {
                    aspectMask     = ImageAspect.Color,
                    mipLevel       = (uint)(i % levels),
                    baseArrayLayer = (uint)(i / levels),
                    layerCount     = 1,
                },
                imageExtent = new()
                {
                    width = size, height = size, depth = 1,
                },
            };
            offset += (ulong)size * size * (ulong)pointSize;
        }
        return copies;
    }

    // Kwadraty rzeźby gruntu z coraz mniejszymi kopiami dla dali.
    Texture UploadRelief()
    {
        const Format format = Format.R16G16B16A16Unorm;
        int levels = System.Numerics.BitOperations.Log2(ReliefMap.Size) + 1;
        var texels = new List<ushort>();
        var copies = new List<BufferImageCopy>();
        ushort[][] layers = ReliefMap.Texels();
        for (int layer = 0; layer < layers.Length; layer++)
        {
            ushort[] level = layers[layer];
            for (int i = 0; i < levels; i++)
            {
                uint side = (uint)ReliefMap.Size >> i;
                copies.Add(new()
                {
                    bufferOffset     = (ulong)texels.Count * sizeof(ushort),
                    imageSubresource =
                    {
                        aspectMask     = ImageAspect.Color,
                        mipLevel       = (uint)i,
                        baseArrayLayer = (uint)layer,
                        layerCount     = 1,
                    },
                    imageExtent      = new()
                    {
                        width = side, height = side, depth = 1,
                    },
                });
                texels.AddRange(level);
                if (side > 1) level = Halved(level, (int)side);
            }
        }
        var info = new ImageCreateInfo
        {
            imageType   = ImageType.Type2D,
            format      = format,
            extent      = new()
            {
                width  = ReliefMap.Size,
                height = ReliefMap.Size,
                depth  = 1,
            },
            mipLevels   = (uint)levels,
            arrayLayers = (uint)layers.Length,
            samples     = 1,
            usage       = ImageUsage.TransferDestination | ImageUsage.Sampled,
        };
        ulong image;
        Check(vkCreateImage(device, &info, null, &image));
        ulong memory = AllocateFor(image);
        Fill(
            image,
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
                    texels)),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(copies));
        ulong view = CreateView(image, ImageViewType.Type2DArray, format);
        foreach (Frame frame in frames)
            AttachVolume(frame.Set, ReliefBinding, view, noiseSampler);
        return new(image, memory, view);
    }

    // Obraz o połowie boku; każdy punkt to średnia czterech.
    static ushort[] Halved(ushort[] texels, int side)
    {
        int half = side / 2;
        var result = new ushort[4 * half * half];
        for (int i = 0; i < result.Length; i++)
        {
            int column = i / 4 % half, row = i / 4 / half;
            int at = 4 * (2 * row * side + 2 * column) + i % 4;
            result[i] = (ushort)((texels[at] + texels[at + 4]
                + texels[at + 4 * side] + texels[at + 4 * side + 4] + 2) / 4);
        }
        return result;
    }

    void Destroy(Texture texture)
    {
        vkDestroyImageView(device, texture.View, null);
        vkDestroyImage(device, texture.Image, null);
        vkFreeMemory(device, texture.Memory, null);
    }

    ulong CreateVolumeImage(Extent3D extent)
    {
        var info = new ImageCreateInfo
        {
            imageType   = ImageType.Type3D,
            format      = Format.R8G8B8A8Unorm,
            extent      = extent,
            mipLevels   = 1,
            arrayLayers = 1,
            samples     = 1,
            usage       = ImageUsage.TransferDestination | ImageUsage.Sampled,
        };
        ulong created;
        Check(vkCreateImage(device, &info, null, &created));
        return created;
    }

    void Fill(
        ulong image,
        ReadOnlySpan<byte> texels,
        ReadOnlySpan<BufferImageCopy> copies)
    {
        var (buffer, memory, mapped) =
            CreateBuffer(texels.Length, BufferUsage.TransferSource);
        texels.CopyTo(new Span<byte>((void*)mapped, texels.Length));

        nint commands = frames[0].Commands;
        BeginCommands(commands);
        Transition(commands, image, ImageUse.Created, ImageUse.Filled);
        fixed (BufferImageCopy* first = copies)
            vkCmdCopyBufferToImage(
                commands, buffer, image,
                ImageLayout.TransferDestination, (uint)copies.Length, first);
        Transition(commands, image, ImageUse.Filled, ImageUse.Sampled);
        SubmitAndWait(commands);
        vkDestroyBuffer(device, buffer, null);
        vkFreeMemory(device, memory, null);
    }

    void SubmitAndWait(nint commands)
    {
        Check(vkEndCommandBuffer(commands));

        var submit = new SubmitInfo
        {
            commandBufferCount = 1,
            pCommandBuffers    = &commands,
        };
        Check(vkQueueSubmit(queue, 1, &submit, 0));
        Check(vkDeviceWaitIdle(device));
    }

    ulong CreateView(ulong image, ImageViewType type, Format format)
    {
        var info = new ImageViewCreateInfo
        {
            image            = image,
            viewType         = type,
            format           = format,
            subresourceRange = Whole(
                format == DepthFormat
                    ? ImageAspect.Depth : ImageAspect.Color),
        };
        ulong created;
        Check(vkCreateImageView(device, &info, null, &created));
        return created;
    }

    ulong CreateSampler(SamplerAddressMode edges)
    {
        var info = new SamplerCreateInfo
        {
            magFilter    = Filter.Linear,
            minFilter    = Filter.Linear,
            addressModeU = edges,
            addressModeV = edges,
            addressModeW = edges,
            mipmapMode   = LinearMipmaps,
            maxLod       = 16,
        };
        ulong created;
        Check(vkCreateSampler(device, &info, null, &created));
        return created;
    }

    void AttachVolume(ulong set, uint binding, ulong view, ulong sampler)
    {
        var image = new DescriptorImageInfo
        {
            sampler     = sampler,
            imageView   = view,
            imageLayout = ImageLayout.ShaderReadOnly,
        };
        var write = new WriteDescriptorSet
        {
            dstSet          = set,
            dstBinding      = binding,
            descriptorCount = 1,
            descriptorType  = DescriptorType.CombinedImageSampler,
            pImageInfo      = &image,
        };
        vkUpdateDescriptorSets(device, 1, &write, 0, null);
    }
}
