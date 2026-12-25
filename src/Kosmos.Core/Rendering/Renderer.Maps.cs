using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

// Mapy prawdziwych powierzchni jako tekstury na sześcianach.
public sealed unsafe partial class Renderer
{
    // Numery jak w terrain.glsl.
    const uint ColorMapsBinding = 10, HeightMapsBinding = 11;
    const uint LightMapsBinding = 12;

    const uint CubeCompatible = 0x10;
    const uint CubeFaces = 6;

    readonly List<Texture> maps = [];

    // Puste miejsca w tablicach map; tekstura musi być w każdym.
    readonly Texture noMap;

    /// <summary>
    /// Wysyła mapy na kartę. Shader poznaje je po numerze na liście.
    /// </summary>
    /// <param name="surfaces">
    /// Najwyżej <see cref="Content.MaxMapped"/> powierzchni.
    /// </param>
    public void LoadMaps(IReadOnlyList<Surface> surfaces)
    {
        for (uint i = 0; i < surfaces.Count; i++)
        {
            Surface surface = surfaces[(int)i];
            LoadMap(ColorMapsBinding, i, surface.Color);
            LoadMap(HeightMapsBinding, i, surface.Height);
            LoadMap(LightMapsBinding, i, surface.Lights);
        }
    }

    void LoadMap(uint binding, uint number, SurfaceMap? map)
    {
        if (map == null) return;
        Texture texture = UploadCube(
            map.Texels,
            map.Kind == MapKind.Color ? Format.Bc1RgbSrgb : Format.R16Unorm,
            map.Size,
            [.. Enumerable.Range(0, map.Levels).Select(map.FaceBytes)]);
        maps.Add(texture);
        foreach (Frame frame in frames)
            AttachMap(frame.Set, binding, number, texture);
    }

    Texture CreateNoMap()
    {
        Texture black = UploadCube(
            new byte[CubeFaces * sizeof(ushort)], Format.R16Unorm, 1,
            [sizeof(ushort)]);
        foreach (Frame frame in frames)
            for (uint binding = ColorMapsBinding;
                binding <= LightMapsBinding; binding++)
                for (uint i = 0; i < Content.MaxMapped; i++)
                    AttachMap(frame.Set, binding, i, black);
        return black;
    }

    void AttachMap(ulong set, uint binding, uint number, Texture texture)
    {
        var image = new DescriptorImageInfo
        {
            sampler     = screenSampler,
            imageView   = texture.View,
            imageLayout = ImageLayout.ShaderReadOnly,
        };
        var write = new WriteDescriptorSet
        {
            dstSet          = set,
            dstBinding      = binding,
            dstArrayElement = number,
            descriptorCount = 1,
            descriptorType  = DescriptorType.CombinedImageSampler,
            pImageInfo      = &image,
        };
        vkUpdateDescriptorSets(device, 1, &write, 0, null);
    }

    // faceBytes to rozmiar jednej ściany na kolejnych poziomach.
    Texture UploadCube(
        ReadOnlySpan<byte> texels, Format format, int size, int[] faceBytes)
    {
        var info = new ImageCreateInfo
        {
            flags       = CubeCompatible,
            imageType   = ImageType.Type2D,
            format      = format,
            extent      = Square(size),
            mipLevels   = (uint)faceBytes.Length,
            arrayLayers = CubeFaces,
            samples     = 1,
            usage       = ImageUsage.TransferDestination | ImageUsage.Sampled,
        };
        ulong image;
        Check(vkCreateImage(device, &info, null, &image));
        ulong memory = AllocateFor(image);

        var copies = new BufferImageCopy[faceBytes.Length];
        ulong offset = 0;
        for (int level = 0; level < copies.Length; level++)
        {
            copies[level] = new()
            {
                bufferOffset     = offset,
                imageSubresource =
                {
                    aspectMask = ImageAspect.Color,
                    mipLevel   = (uint)level,
                    layerCount = CubeFaces,
                },
                imageExtent      = Square(size >> level),
            };
            offset += (ulong)faceBytes[level] * CubeFaces;
        }
        Fill(image, texels, copies);
        return new(
            image, memory, CreateView(image, ImageViewType.Cube, format));
    }

    static Extent3D Square(int size) => new()
    {
        width  = (uint)size,
        height = (uint)size,
        depth  = 1,
    };
}
