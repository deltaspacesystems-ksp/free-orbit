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
    const uint ShapesBinding = 13, StrokesBinding = 14, FleetBinding = 15;

    const uint LinearMipmaps = 1;

    static readonly ImageSubresourceRange WholeImage = new()
    {
        aspectMask = ImageAspect.Color,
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

        /// <summary>Pamięć bufora, od sceny do kresek fontu.</summary>
        public required byte* Mapped { get; init; }

        /// <summary>Czy karta zmierzyła już tę klatkę.</summary>
        public bool Timed { get; set; }
    }

    readonly record struct Texture(ulong Image, ulong Memory, ulong View);

    // Do czego obraz służy przed zmianą i po niej.
    readonly record struct ImageUse(
        ImageLayout Layout, PipelineStages Stage, AccessFlags Access)
    {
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
        nint commands, ulong image, in ImageUse from, in ImageUse to)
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
            subresourceRange    = WholeImage,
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
            BufferUsage.UniformBuffer | BufferUsage.StorageBuffer);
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

    void Destroy(Frame frame)
    {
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
        ulong memory = Allocate(
            needs,
            MemoryProperties.HostVisible | MemoryProperties.HostCoherent);
        Check(vkBindBufferMemory(device, buffer, memory, 0));
        void* mapped;
        Check(vkMapMemory(device, memory, 0, needs.size, 0, &mapped));
        return (buffer, memory, (nint)mapped);
    }

    // Pamięć karty dla obrazu, od razu z nim połączona.
    ulong AllocateFor(ulong image)
    {
        MemoryRequirements needs;
        vkGetImageMemoryRequirements(device, image, &needs);
        ulong memory = Allocate(needs, MemoryProperties.DeviceLocal);
        Check(vkBindImageMemory(device, image, memory, 0));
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
            "Karta nie ma potrzebnego rodzaju pamięci.");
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

        var bindings = stackalloc DescriptorSetLayoutBinding[]
        {
            Binding(SceneBinding, DescriptorType.UniformBuffer),
            Binding(LinesBinding, DescriptorType.StorageBuffer),
            Binding(NoiseBinding, image),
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
            Binding(ShapesBinding, DescriptorType.StorageBuffer),
            Binding(StrokesBinding, DescriptorType.StorageBuffer),
            Binding(FleetBinding, DescriptorType.StorageBuffer),
        };
        var info = new DescriptorSetLayoutCreateInfo
        {
            bindingCount = 16,
            pBindings    = bindings,
        };
        ulong created;
        Check(vkCreateDescriptorSetLayout(device, &info, null, &created));
        return created;
    }

    ulong CreateSetPool()
    {
        static DescriptorPoolSize PerFrame(DescriptorType type, uint count) =>
            new() { type = type, descriptorCount = count * FrameCount };

        var sizes = stackalloc DescriptorPoolSize[]
        {
            PerFrame(DescriptorType.UniformBuffer, 1),
            PerFrame(DescriptorType.StorageBuffer, 5),
            PerFrame(
                DescriptorType.CombinedImageSampler,
                3 * VolumeLayers + 5 + 3 * Content.MaxMapped),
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
            set, ShapesBinding, DescriptorType.StorageBuffer,
            buffer, ShapesStart, ShapesSize);
        AttachBuffer(
            set, StrokesBinding, DescriptorType.StorageBuffer,
            buffer, StrokesStart, StrokesSize);
        AttachBuffer(
            set, FleetBinding, DescriptorType.StorageBuffer,
            buffer, FleetStart, FleetSize);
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

    // Sześcian o krawędzi size, cztery bajty na punkt.
    Texture UploadVolume(byte[] texels, int size)
    {
        var extent = new Extent3D
        {
            width  = (uint)size,
            height = (uint)size,
            depth  = (uint)size,
        };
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
        foreach (Frame frame in frames) AttachNoise(frame.Set, view);
        return new(image, memory, view);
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
            subresourceRange = WholeImage,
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

    void AttachNoise(ulong set, ulong view)
    {
        var image = new DescriptorImageInfo
        {
            sampler     = noiseSampler,
            imageView   = view,
            imageLayout = ImageLayout.ShaderReadOnly,
        };
        var write = new WriteDescriptorSet
        {
            dstSet          = set,
            dstBinding      = NoiseBinding,
            descriptorCount = 1,
            descriptorType  = DescriptorType.CombinedImageSampler,
            pImageInfo      = &image,
        };
        vkUpdateDescriptorSets(device, 1, &write, 0, null);
    }
}
