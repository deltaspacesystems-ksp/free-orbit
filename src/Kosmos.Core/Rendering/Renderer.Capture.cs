using System.Buffers.Binary;
using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

// Zapis gotowego obrazu do pliku.
public sealed unsafe partial class Renderer
{
    const int BitmapHeader = 54;

    string? captureFile;
    (ulong Buffer, ulong Memory, nint Mapped) captured;

    /// <summary>Zapisze następną klatkę jako plik BMP.</summary>
    /// <param name="file">Ścieżka pliku.</param>
    internal void SaveNext(string file) => captureFile = file;

    // Woła się między rysowaniem a pokazaniem obrazu.
    void CopyForCapture(nint commands)
    {
        captured = CreateBuffer(
            Width * Height * 4, BufferUsage.TransferDestination);
        var copy = new BufferImageCopy
        {
            imageSubresource =
            {
                aspectMask = ImageAspect.Color,
                layerCount = 1,
            },
            imageExtent = new()
            {
                width  = (uint)Width,
                height = (uint)Height,
                depth  = 1,
            },
        };
        Transition(
            commands, CurrentImage.Image, ImageUse.Drawn, ImageUse.Copied);
        vkCmdCopyImageToBuffer(
            commands, CurrentImage.Image, ImageLayout.TransferSource,
            captured.Buffer, 1, &copy);
    }

    void WriteCapture()
    {
        Check(vkDeviceWaitIdle(device));
        int size = Width * Height * 4;
        Span<byte> header = stackalloc byte[BitmapHeader];
        header.Clear();
        "BM"u8.CopyTo(header);
        void Write(Span<byte> header, int at, int value) =>
            BinaryPrimitives.WriteInt32LittleEndian(header[at..], value);
        Write(header, 2, BitmapHeader + size);
        Write(header, 10, BitmapHeader);
        Write(header, 14, 40);
        Write(header, 18, Width);
        Write(header, 22, -Height);         // wiersze od góry
        Write(header, 26, 1 | 32 << 16);    // jedna warstwa, 32 bity
        Write(header, 34, size);
        using (FileStream file = File.Create(captureFile!))
        {
            file.Write(header);
            file.Write(new ReadOnlySpan<byte>((void*)captured.Mapped, size));
        }
        captureFile = null;
        vkDestroyBuffer(device, captured.Buffer, null);
        vkFreeMemory(device, captured.Memory, null);
    }
}
