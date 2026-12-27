using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

// Obrazy, które trafiają na ekran.
public sealed unsafe partial class Renderer
{
    /// <param name="Image">Obraz należący do okna.</param>
    /// <param name="View">Widok, po którym się rysuje.</param>
    /// <param name="Rendered">Semafor: rysowanie skończone.</param>
    readonly record struct ScreenImage(
        ulong Image, ulong View, ulong Rendered);

    ulong swapchain;
    ScreenImage[] screenImages = [];
    uint imageIndex;
    bool swapchainOutdated;

    ScreenImage CurrentImage => screenImages[imageIndex];

    bool PrepareSwapchain(int width, int height)
    {
        if (width <= 0 || height <= 0) return false;
        bool ready = swapchain != 0
            && !swapchainOutdated
            && (width, height) == (Width, Height);
        return ready || RecreateSwapchain(width, height);
    }

    bool RecreateSwapchain(int width, int height)
    {
        Check(vkDeviceWaitIdle(device));
        SurfaceCapabilities limits;
        Check(vkGetPhysicalDeviceSurfaceCapabilitiesKHR(
            gpu, surface, &limits));
        Extent2D size = ChooseSize(limits, width, height);
        if (size.width == 0 || size.height == 0) return false;

        ulong created = CreateSwapchain(limits, size);
        DestroySwapchain();
        swapchain = created;
        screenImages = [.. ListSwapchainImages().Select(PrepareImage)];
        Width = (int)size.width;
        Height = (int)size.height;
        swapchainOutdated = false;
        RecreateTargets();
        return true;
    }

    static Extent2D ChooseSize(
        in SurfaceCapabilities limits, int width, int height)
    {
        // Zwykle rozmiar dyktuje okno; maksimum znaczy "wybierz sam".
        if (limits.currentExtent.width != uint.MaxValue)
            return limits.currentExtent;
        Extent2D min = limits.minImageExtent, max = limits.maxImageExtent;
        return new()
        {
            width  = Math.Clamp((uint)width, min.width, max.width),
            height = Math.Clamp((uint)height, min.height, max.height),
        };
    }

    ulong CreateSwapchain(in SurfaceCapabilities limits, Extent2D size)
    {
        // Jeden obraz zapasu, żeby nie czekać na ekran; 0 = bez limitu.
        uint count = limits.minImageCount + 1;
        if (limits.maxImageCount > 0)
            count = Math.Min(count, limits.maxImageCount);
        var info = new SwapchainCreateInfo
        {
            surface          = surface,
            minImageCount    = count,
            imageFormat      = surfaceFormat.format,
            imageColorSpace  = surfaceFormat.colorSpace,
            imageExtent      = size,
            imageArrayLayers = 1,
            imageUsage       = ImageUsage.ColorAttachment
                | ImageUsage.TransferSource & (ImageUsage)limits
                    .supportedUsageFlags,
            preTransform     = limits.currentTransform,
            compositeAlpha   = CompositeAlpha.Opaque,
            presentMode      = PresentMode.Fifo,
            clipped          = 1,
            oldSwapchain     = swapchain,
        };
        ulong created;
        Check(vkCreateSwapchainKHR(device, &info, null, &created));
        return created;
    }

    ulong[] ListSwapchainImages()
    {
        uint count = 0;
        Check(vkGetSwapchainImagesKHR(device, swapchain, &count, null));
        var list = new ulong[count];
        fixed (ulong* first = list)
            Check(vkGetSwapchainImagesKHR(device, swapchain, &count, first));
        return list;
    }

    ScreenImage PrepareImage(ulong image) => new(
        image,
        CreateView(image, ImageViewType.Type2D, surfaceFormat.format),
        CreateSemaphore());

    void DestroySwapchain()
    {
        foreach (ScreenImage image in screenImages)
        {
            vkDestroyImageView(device, image.View, null);
            vkDestroySemaphore(device, image.Rendered, null);
        }
        if (swapchain != 0) vkDestroySwapchainKHR(device, swapchain, null);
    }

    // Czeka, aż karta skończy poprzednią klatkę z tej samej puli.
    bool AcquireImage()
    {
        ulong finished = CurrentFrame.Finished;
        Check(vkWaitForFences(device, 1, &finished, 1, ulong.MaxValue));
        ReleaseCopied(CurrentFrame);
        uint acquired;
        Result result = vkAcquireNextImageKHR(
            device, swapchain, ulong.MaxValue,
            CurrentFrame.ImageReady, 0, &acquired);
        if (result == Result.OutOfDate)
        {
            swapchainOutdated = true;
            return false;
        }
        if (result != Result.Suboptimal) Check(result);
        Check(vkResetFences(device, 1, &finished));
        imageIndex = acquired;
        return true;
    }

    void Present()
    {
        ulong rendered = CurrentImage.Rendered, target = swapchain;
        uint image = imageIndex;
        var info = new PresentInfo
        {
            waitSemaphoreCount = 1,
            pWaitSemaphores    = &rendered,
            swapchainCount     = 1,
            pSwapchains        = &target,
            pImageIndices      = &image,
        };
        Result result = vkQueuePresentKHR(queue, &info);
        if (result is Result.OutOfDate or Result.Suboptimal)
            swapchainOutdated = true;
        else
            Check(result);
    }
}
