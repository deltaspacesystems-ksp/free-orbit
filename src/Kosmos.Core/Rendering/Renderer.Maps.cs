using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

// Mapy prawdziwych powierzchni jako tekstury na sześcianach. Na karcie są
// tylko ciała, które zajmują najwięcej ekranu, w szczegółach takich, jakie
// widać. Resztę wczytuje w tle, po jednej mapie naraz.
public sealed unsafe partial class Renderer
{
    // Numery jak w terrain.glsl i clouds.glsl.
    const uint ColorMapsBinding = 10, HeightMapsBinding = 11;
    const uint LightMapsBinding = 12, CloudMapsBinding = 17;

    static readonly uint[] mapBindings =
    [
        ColorMapsBinding, HeightMapsBinding, LightMapsBinding,
        CloudMapsBinding,
    ];

    const uint CubeCompatible = 0x10;
    const uint CubeFaces = 6;

    // Tyle bajtów mapy na klatkę karta przyjmuje bez widocznego zacięcia.
    const int CopiedPerFrame = 8 << 20;

    // Karta bez formatów BC, jak w iPhonie, dostaje zwykłe piksele. Zajmują
    // cztery do ośmiu razy więcej, więc największe mapy by się nie zmieściły.
    const int LargestUnpacked = 2048;

    // Czy karta zna formaty BC1 i BC3; ustawia CreateDevice.
    bool knowsBlocks;

    // Mapa schodzi do mniejszej dopiero, gdy jest dużo za dokładna. Inaczej
    // na granicy odległości wczytywałaby się w kółko.
    const double TooDetailed = 2;

    // Mapy jednego ciała; miejsce na liście to numer w shaderach.
    sealed class MapSlot
    {
        public Surface? Surface;
        public double Wanted;           // punktów na krawędź ściany
        public readonly CardMap?[] Maps = new CardMap?[mapBindings.Length];
    }

    sealed record CardMap(Texture Texture, int Size);

    // Mapa w drodze na kartę.
    sealed class MapUpload
    {
        public required MapSlot Slot { get; init; }
        public required Surface Surface { get; init; }
        public required int Kind { get; init; }
        public required CardMap Map { get; init; }
        public required ulong Buffer { get; init; }
        public required ulong Memory { get; init; }
        public required BufferImageCopy[] Copies { get; init; }
        public required int[] Bytes { get; init; }
        public int Copied { get; set; }
    }

    // Co jest podpięte do zbioru jednej klatki. Wolno to zmieniać tylko
    // wtedy, gdy karta tej klatki już nie czyta.
    sealed class AttachedMaps
    {
        public readonly Surface?[] Surfaces = new Surface?[Content.MaxMapped];
        public readonly ulong[] Views =
            new ulong[Content.MaxMapped * mapBindings.Length];
    }

    readonly MapSlot[] slots =
        [.. Enumerable.Range(0, Content.MaxMapped).Select(_ => new MapSlot())];
    readonly AttachedMaps[] attached = [new(), new()];
    readonly List<(Texture Texture, int Frames)> retired = [];

    // Mapy, których nie udało się wczytać; drugi raz nie próbujemy.
    readonly HashSet<SurfaceMap> broken = [];

    Task<MapUpload>? loadingMap;
    SurfaceMap? loadedMap;
    MapUpload? upload;

    // Puste miejsca w tablicach map; tekstura musi być w każdym.
    readonly Texture noMap;

    /// <summary>
    /// Czy wszystkie potrzebne mapy są już na karcie, w pełnych
    /// szczegółach.
    /// </summary>
    internal bool MapsReady =>
        PartReady && loadingMap == null && upload == null
        && NextMap() == null
        && attached.All(maps => slots.Index().All(slot =>
            maps.Surfaces[slot.Index] == slot.Item.Surface));

    /// <summary>
    /// Błąd ostatniej mapy, której nie dało się wczytać; po odczytaniu
    /// znika.
    /// </summary>
    public string? MapTrouble
    {
        get => (field, field = null).Item1;
        private set;
    }

    /// <summary>
    /// Numer map tej powierzchni w shaderach w tej klatce albo -1, gdy nie
    /// ma ich na karcie.
    /// </summary>
    public int MapNumber(Surface? surface) => surface == null
        ? -1
        : Array.IndexOf(attached[frameIndex].Surfaces, surface);

    /// <summary>
    /// Mówi, które mapy są potrzebne. Wołać między <see cref="Begin"/>
    /// a <see cref="Scene"/>; nowe mapy pokażą się w którejś z następnych
    /// klatek.
    /// </summary>
    /// <param name="wanted">
    /// Powierzchnie i ile punktów na krawędź ściany się przyda, od
    /// najważniejszej. Liczy się tylko <see cref="Content.MaxMapped"/>
    /// pierwszych.
    /// </param>
    public void StreamMaps(
        ReadOnlySpan<(Surface Surface, double Wanted)> wanted)
    {
        wanted = wanted[..Math.Min(wanted.Length, slots.Length)];
        foreach (MapSlot slot in slots)
            if (slot.Surface != null && Find(wanted, slot.Surface) < 0)
                Vacate(slot);
        foreach (var (surface, size) in wanted)
        {
            MapSlot slot = SlotOf(surface) ?? SlotOf(null)!;
            (slot.Surface, slot.Wanted) = (surface, size);
        }
        if (upload == null) TakeLoaded();
        if (upload != null) ContinueUpload();
        else if (loadingMap == null && NextMap() is { } next)
            StartLoading(next);
    }

    static int Find(
        ReadOnlySpan<(Surface Surface, double Wanted)> wanted,
        Surface surface)
    {
        for (int i = 0; i < wanted.Length; i++)
            if (ReferenceEquals(wanted[i].Surface, surface)) return i;
        return -1;
    }

    MapSlot? SlotOf(Surface? surface) => Array.Find(
        slots, slot => ReferenceEquals(slot.Surface, surface));

    void Vacate(MapSlot slot)
    {
        slot.Surface = null;
        for (int kind = 0; kind < slot.Maps.Length; kind++)
            Replace(slot, kind, null);
    }

    void Replace(MapSlot slot, int kind, CardMap? map)
    {
        // Obie klatki muszą najpierw przestać jej używać.
        if (slot.Maps[kind] is { } old)
            retired.Add((old.Texture, FrameCount + 1));
        slot.Maps[kind] = map;
    }

    static SurfaceMap? MapOf(Surface surface, int kind) =>
        mapBindings[kind] switch
        {
            ColorMapsBinding  => surface.Color,
            HeightMapsBinding => surface.Height,
            LightMapsBinding  => surface.Lights,
            _                 => surface.Clouds,
        };

    // Najpierw cokolwiek dla każdego ciała, potem szczegóły tych, którym
    // brakuje ich najbardziej.
    (MapSlot Slot, int Kind, int Size)? NextMap()
    {
        (MapSlot, int, int)? best = null;
        double mostUrgent = 0;
        foreach (MapSlot slot in slots)
        {
            if (slot.Surface is not { } surface) continue;
            for (int kind = 0; kind < slot.Maps.Length; kind++)
            {
                if (MapOf(surface, kind) is not { } map
                    || broken.Contains(map)) continue;
                int now = slot.Maps[kind]?.Size ?? 0;
                int size = SizeOnCard(map, now == 0 ? 0 : slot.Wanted);
                double urgent = now == 0 ? double.MaxValue
                    : size > now ? slot.Wanted / now
                    : SizeOnCard(map, slot.Wanted * TooDetailed) < now ? 1e-3
                    : 0;
                if (urgent <= mostUrgent) continue;
                (best, mostUrgent) = ((slot, kind, size), urgent);
            }
        }
        return best;
    }

    bool IsUnpacked(SurfaceMap map) => !knowsBlocks
        && map.Kind is MapKind.Color or MapKind.Clouds;

    int SizeOnCard(SurfaceMap map, double wanted) => Math.Min(
        map.SizeFor(wanted), IsUnpacked(map) ? LargestUnpacked : int.MaxValue);

    void StartLoading((MapSlot Slot, int Kind, int Size) next)
    {
        Surface surface = next.Slot.Surface!;
        SurfaceMap map = MapOf(surface, next.Kind)!;
        loadedMap = map;
        loadingMap = Task.Run(() =>
            LoadMap(next.Slot, surface, next.Kind, map, next.Size));
    }

    void TakeLoaded()
    {
        if (loadingMap is not { IsCompleted: true } finished) return;
        loadingMap = null;
        if (finished.IsCompletedSuccessfully)
        {
            upload = finished.Result;
            return;
        }
        // Zostaje to, co było: mniej dokładna mapa albo sam kolor.
        broken.Add(loadedMap!);
        MapTrouble = finished.Exception!.InnerException!.Message;
    }

    // Działa w tle. Tworzyć obrazy i bufory wolno z każdego wątku, tylko
    // kolejka karty należy do rysowania.
    // shortcut: gdy karcie zabraknie pamięci w połowie, to, co już
    // powstało, zwolni dopiero koniec gry.
    MapUpload LoadMap(
        MapSlot slot, Surface surface, int kind, SurfaceMap map, int size)
    {
        bool unpacked = IsUnpacked(map);
        int[] faceBytes =
        [
            .. Enumerable.Range(0, map.LevelsFrom(size))
                .Select(level => unpacked
                    ? (size >> level) * (size >> level) * 4
                    : map.FaceBytes(size >> level)),
        ];
        var (buffer, memory, mapped) = CreateBuffer(
            faceBytes.Sum() * (int)CubeFaces, BufferUsage.TransferSource);
        if (unpacked) ReadUnpacked(map, size, faceBytes, mapped);
        else map.Read(size, mapped);
        var (copies, bytes) = DescribeCopies(size, faceBytes);
        Format format = map.Kind switch
        {
            MapKind.Color when unpacked  => Format.R8G8B8A8Srgb,
            MapKind.Clouds when unpacked => Format.R8G8B8A8Unorm,
            MapKind.Color                => Format.Bc1RgbSrgb,
            MapKind.Clouds               => Format.Bc3RgbaUnorm,
            _              => Format.R16Unorm,
        };
        return new()
        {
            Slot    = slot,
            Surface = surface,
            Kind    = kind,
            Map     = new(CreateCube(format, size, map.LevelsFrom(size)), size),
            Buffer  = buffer,
            Memory  = memory,
            Copies  = copies,
            Bytes   = bytes,
        };
    }

    static void ReadUnpacked(
        SurfaceMap map, int size, int[] faceBytes, nint target)
    {
        var blocks = new byte[map.BytesFrom(size)];
        fixed (byte* start = blocks) map.Read(size, (nint)start);
        int from = 0;
        var to = (byte*)target;
        for (int level = 0; level < faceBytes.Length; level++)
            for (int face = 0; face < CubeFaces; face++)
            {
                int side = size >> level, packed = map.FaceBytes(side);
                BlockDecoder.Decode(
                    blocks.AsSpan(from, packed), map.Kind == MapKind.Clouds,
                    side, new(to, faceBytes[level]));
                from += packed;
                to += faceBytes[level];
            }
    }

    // Przesyła mapę po kawałku na klatkę, a po ostatnim ją podmienia.
    void ContinueUpload()
    {
        MapUpload now = upload!;
        nint commands = CurrentFrame.Commands;
        ulong image = now.Map.Texture.Image;
        if (now.Copied == 0)
            Transition(commands, image, ImageUse.Created, ImageUse.Filled);
        int first = now.Copied, bytes = 0;
        while (now.Copied < now.Copies.Length && bytes < CopiedPerFrame)
            bytes += now.Bytes[now.Copied++];
        fixed (BufferImageCopy* copies = now.Copies)
            vkCmdCopyBufferToImage(
                commands, now.Buffer, image, ImageLayout.TransferDestination,
                (uint)(now.Copied - first), copies + first);
        if (now.Copied < now.Copies.Length) return;

        Transition(commands, image, ImageUse.Filled, ImageUse.Sampled);
        upload = null;
        retiredBuffers.Add((now.Buffer, now.Memory, FrameCount + 1));
        // W czasie wczytywania ciało mogło zniknąć z oczu.
        if (ReferenceEquals(now.Slot.Surface, now.Surface))
            Replace(now.Slot, now.Kind, now.Map);
        else
            retired.Add((now.Map.Texture, FrameCount + 1));
    }

    readonly List<(ulong Buffer, ulong Memory, int Frames)> retiredBuffers =
        [];

    // Woła się na początku klatki, gdy karta skończyła jej poprzednią
    // wersję, a przed podpięciem zbioru do poleceń.
    void AttachNewMaps()
    {
        AttachedMaps now = attached[frameIndex];
        for (int number = 0; number < slots.Length; number++)
        {
            MapSlot slot = slots[number];
            for (int kind = 0; kind < slot.Maps.Length; kind++)
            {
                Texture texture = slot.Maps[kind]?.Texture ?? noMap;
                ref ulong view =
                    ref now.Views[number * mapBindings.Length + kind];
                if (view == texture.View) continue;
                AttachMap(
                    CurrentFrame.Set, mapBindings[kind], (uint)number,
                    texture);
                view = texture.View;
            }
            now.Surfaces[number] = Complete(slot) ? slot.Surface : null;
        }
        DestroyRetired();
    }

    // Czy ma już wszystkie swoje mapy, choćby niedokładne.
    bool Complete(MapSlot slot) => slot.Surface is { } surface
        && slot.Maps.Index().All(map => map.Item != null
            || MapOf(surface, map.Index) is not { } missing
            || broken.Contains(missing) && missing != surface.Color);

    void DestroyRetired()
    {
        for (int i = retired.Count - 1; i >= 0; i--)
        {
            var (texture, left) = retired[i];
            if (left > 1)
            {
                retired[i] = (texture, left - 1);
                continue;
            }
            Destroy(texture);
            retired.RemoveAt(i);
        }
        for (int i = retiredBuffers.Count - 1; i >= 0; i--)
        {
            var (buffer, memory, left) = retiredBuffers[i];
            if (left > 1)
            {
                retiredBuffers[i] = (buffer, memory, left - 1);
                continue;
            }
            DestroyBuffer(buffer, memory);
            retiredBuffers.RemoveAt(i);
        }
    }

    void DestroyBuffer(ulong buffer, ulong memory)
    {
        vkDestroyBuffer(device, buffer, null);
        vkFreeMemory(device, memory, null);
    }

    // Karta już nic nie robi.
    void DestroyMaps()
    {
        if (loadingMap != null)
        {
            Task.WaitAny(loadingMap);
            TakeLoaded();
        }
        if (upload is { } waiting)
        {
            Destroy(waiting.Map.Texture);
            DestroyBuffer(waiting.Buffer, waiting.Memory);
        }
        foreach (var (texture, _) in retired) Destroy(texture);
        foreach (var (buffer, memory, _) in retiredBuffers)
            DestroyBuffer(buffer, memory);
        foreach (MapSlot slot in slots)
            foreach (CardMap? map in slot.Maps)
                if (map != null) Destroy(map.Texture);
        Destroy(noMap);
    }

    // Zbiory klatek dostaną ją na początku swoich pierwszych klatek.
    Texture CreateNoMap()
    {
        Texture black = CreateCube(Format.R16Unorm, 1, 1);
        Fill(
            black.Image, new byte[CubeFaces * sizeof(ushort)],
            DescribeCopies(1, [sizeof(ushort)]).Copies);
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

    Texture CreateCube(Format format, int size, int levels)
    {
        var info = new ImageCreateInfo
        {
            flags       = CubeCompatible,
            imageType   = ImageType.Type2D,
            format      = format,
            extent      = Square(size),
            mipLevels   = (uint)levels,
            arrayLayers = CubeFaces,
            samples     = 1,
            usage       = ImageUsage.TransferDestination | ImageUsage.Sampled,
        };
        ulong image;
        Check(vkCreateImage(device, &info, null, &image));
        ulong memory = AllocateFor(image);
        return new(
            image, memory, CreateView(image, ImageViewType.Cube, format));
    }

    // Osobna kopia dla każdej ściany na każdym poziomie. faceBytes to
    // rozmiar jednej ściany na kolejnych poziomach.
    static (BufferImageCopy[] Copies, int[] Bytes) DescribeCopies(
        int size, int[] faceBytes)
    {
        var copies = new BufferImageCopy[faceBytes.Length * CubeFaces];
        var bytes = new int[copies.Length];
        ulong offset = 0;
        for (int i = 0; i < copies.Length; i++)
        {
            int level = i / (int)CubeFaces;
            copies[i] = new()
            {
                bufferOffset     = offset,
                imageSubresource =
                {
                    aspectMask     = ImageAspect.Color,
                    mipLevel       = (uint)level,
                    baseArrayLayer = (uint)i % CubeFaces,
                    layerCount     = 1,
                },
                imageExtent      = Square(size >> level),
            };
            bytes[i] = faceBytes[level];
            offset += (ulong)bytes[i];
        }
        return (copies, bytes);
    }

    static Extent3D Square(int size) => new()
    {
        width  = (uint)size,
        height = (uint)size,
        depth  = 1,
    };
}
