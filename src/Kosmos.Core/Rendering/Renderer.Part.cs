using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

// Jedna mapa dla wszystkich wystąpień największej części na ekranie.
// Dwie warstwy RGBA8 z pełną piramidą zajmują do 10,67 MiB.
// Podczas zmiany najwyżej stara mapa, nowa i jeden bufor przesyłowy.
public sealed unsafe partial class Renderer
{
    readonly record struct Request(int Model, PartMap Map, int Level);
    sealed record Transfer(
        Request Request, ulong Buffer, ulong Memory, BufferImageCopy[] Copies);

    readonly HashSet<PartMap> rejected = [];
    Task<Transfer?>? readingPart;
    Request pending;
    bool hasPartMaps;
    Request? resident;
    readonly ulong[] partViews = new ulong[FrameCount];
    Texture partTexture;
    int boundPart = -1, cooldown;
    bool PartReady { get; set; } = true;

    // Podpinamy wyłącznie do wolnej klatki przed nagrywaniem poleceń.
    // Bez mapy wystarczy dowolny poprawny widok tablicy 2D.
    void AttachPart()
    {
        boundPart = resident?.Model ?? -1;
        Texture texture = resident == null ? reliefMaps : partTexture;
        if (partViews[frameIndex] != texture.View)
        {
            AttachMap(CurrentFrame.Set, PartBinding, 0, texture);
            partViews[frameIndex] = texture.View;
        }
        if (cooldown > 0) cooldown--;
    }

    Request? WantedPart(ModelList list)
    {
        Request? best = null;
        float largest = 0;
        foreach (var entry in list.Entries)
        {
            if (!entry.Seen) continue;
            Model model = allModels[entry.Model];
            if (model.Surface is not { } map || rejected.Contains(map))
                continue;
            float scale = entry.Instance.Scale;
            float pixels = model.Radius * scale / Math.Max(entry.Pixel, 1e-8f);
            // Przy podobnej wielkości unikamy ciągłych zamian.
            bool current = resident?.Model == entry.Model;
            float priority = current ? pixels * 1.25f : pixels;
            if (priority <= largest) continue;
            largest = priority;
            int level = map.LevelFor(entry.Pixel, scale);
            if (current && level == resident!.Value.Level + 1)
                level--;
            best = new(entry.Model, map, level);
        }
        return best;
    }

    void StreamPart(ModelList list)
    {
        if (!hasPartMaps) return;
        Request? wanted = WantedPart(list);
        if (readingPart is { IsCompleted: true } done)
        {
            readingPart = null;
            if (done.IsCompletedSuccessfully && done.Result is { } transfer)
            {
                if (transfer.Request == wanted)
                {
                    CopyPart(transfer);
                    wanted = WantedPart(list);
                }
                else
                    DestroyBuffer(transfer.Buffer, transfer.Memory);
            }
            else
            {
                rejected.Add(pending.Map);
                MapTrouble = done.Exception?.GetBaseException().Message
                    ?? "Cannot read part texture.";
                wanted = WantedPart(list);
            }
        }
        if (wanted == null && resident != null) RetirePart();
        if (cooldown == 0 && readingPart == null
            && wanted is { } next && next != resident)
        {
            pending = next;
            readingPart = Task.Run(() => ReadPart(next));
        }
        PartReady = readingPart == null && wanted == resident
            && partViews[frameIndex] == (resident == null
                ? reliefMaps.View : partTexture.View);
    }

    // Kolejność jak w KPBR: obie warstwy poziomu, potem mniejszy poziom.
    internal static BufferImageCopy[] PartCopies(
        PartMap map, int first, out int bytes)
    {
        var copies = new BufferImageCopy[map.Count - first];
        bytes = 0;
        for (int i = 0; i < copies.Length; i++)
        {
            var (width, height) = map.Size(first + i);
            copies[i] = new()
            {
                bufferOffset = (ulong)bytes,
                imageSubresource =
                {
                    aspectMask = ImageAspect.Color,
                    mipLevel = (uint)i,
                    layerCount = 2,
                },
                imageExtent = new()
                {
                    width = (uint)width, height = (uint)height, depth = 1,
                },
            };
            bytes += width * height * 8;
        }
        return copies;
    }

    Transfer? ReadPart(Request request)
    {
        var copies = PartCopies(request.Map, request.Level, out int bytes);
        var (buffer, memory, mapped) =
            CreateBuffer(bytes, BufferUsage.TransferSource);
        try
        {
            for (int i = 0; i < copies.Length; i++)
            {
                int level = request.Level + i;
                var (width, height) = request.Map.Size(level);
                byte* start = (byte*)mapped + copies[i].bufferOffset;
                var data = new Span<byte>(start, width * height * 8);
                if (!request.Map.TryRead(level, data))
                {
                    DestroyBuffer(buffer, memory);
                    return null;
                }
            }
            return new(request, buffer, memory, copies);
        }
        catch
        {
            DestroyBuffer(buffer, memory);
            throw;
        }
    }

    void CopyPart(Transfer transfer)
    {
        CurrentFrame.Finishing.Add((transfer.Buffer, transfer.Memory));
        var info = new ImageCreateInfo
        {
            imageType   = ImageType.Type2D,
            format      = Format.R8G8B8A8Unorm,
            extent      = transfer.Copies[0].imageExtent,
            mipLevels   = (uint)transfer.Copies.Length,
            arrayLayers = 2,
            samples     = 1,
            usage       = ImageUsage.TransferDestination | ImageUsage.Sampled,
        };
        ulong image = 0, memory = 0, view;
        try
        {
            ulong created;
            Check(vkCreateImage(device, &info, null, &created));
            image = created;
            memory = AllocateFor(image);
            view = CreateView(image, ImageViewType.Type2DArray, info.format);
        }
        catch (InvalidOperationException error)
        {
            Destroy(new Texture(image, memory, 0));
            rejected.Add(transfer.Request.Map);
            MapTrouble = error.Message;
            return;
        }
        nint commands = CurrentFrame.Commands;
        Transition(commands, image, ImageUse.Created, ImageUse.Filled);
        fixed (BufferImageCopy* copies = transfer.Copies)
            vkCmdCopyBufferToImage(
                commands, transfer.Buffer, image,
                ImageLayout.TransferDestination, info.mipLevels, copies);
        Transition(commands, image, ImageUse.Filled, ImageUse.Sampled);
        if (resident != null) RetirePart();
        partTexture = new(image, memory, view);
        resident = transfer.Request;
        cooldown = FrameCount + 1;
    }

    void RetirePart()
    {
        retired.Add((partTexture, FrameCount + 1));
        resident = null;
        cooldown = FrameCount + 1;
    }

    void DestroyPart()
    {
        if (readingPart is { } task)
        {
            Task.WaitAny(task);
            if (task.IsCompletedSuccessfully && task.Result is { } transfer)
                DestroyBuffer(transfer.Buffer, transfer.Memory);
        }
        if (resident != null) Destroy(partTexture);
    }
}
