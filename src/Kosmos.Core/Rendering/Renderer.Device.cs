using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

// Wybór i uruchomienie karty graficznej.
public sealed unsafe partial class Renderer
{
    static nint CreateInstance(ReadOnlySpan<byte> surfaceExtension)
    {
        fixed (byte* common = "VK_KHR_surface"u8, platform = surfaceExtension)
        {
            byte** extensions = stackalloc byte*[] { common, platform };
            var application = new ApplicationInfo { apiVersion = Version13 };
            var info = new InstanceCreateInfo
            {
                pApplicationInfo        = &application,
                enabledExtensionCount   = 2,
                ppEnabledExtensionNames = extensions,
            };
            nint created;
            Check(vkCreateInstance(&info, null, &created));
            return created;
        }
    }

    // Najlepiej osobna karta; zintegrowana tylko, gdy nie ma innej.
    (nint Gpu, uint QueueFamily) PickGpu()
    {
        (nint, uint)? integrated = null;
        foreach (nint candidate in ListGpus())
        {
            if (FindQueueFamily(candidate) is not { } family) continue;
            var (version, type) = Describe(candidate);
            if (version < Version13) continue;
            if (type == PhysicalDeviceType.DiscreteGpu)
                return (candidate, family);
            integrated ??= (candidate, family);
        }
        return integrated ?? throw new NotSupportedException(
            "No graphics card with Vulkan 1.3. Update the driver.");
    }

    nint[] ListGpus()
    {
        uint count = 0;
        Check(vkEnumeratePhysicalDevices(instance, &count, null));
        var list = new nint[count];
        fixed (nint* first = list)
            Check(vkEnumeratePhysicalDevices(instance, &count, first));
        return list;
    }

    static (uint Version, PhysicalDeviceType Type) Describe(nint candidate)
    {
        // VkPhysicalDeviceProperties ma 824 bajty i zaczyna się od pięciu
        // pól uint: apiVersion, driverVersion, vendorID, deviceID, deviceType.
        uint* properties = stackalloc uint[256];
        vkGetPhysicalDeviceProperties(candidate, (byte*)properties);
        return (properties[0], (PhysicalDeviceType)properties[4]);
    }

    // Pierwsza rodzina kolejek, która umie rysować i pokazywać w oknie.
    uint? FindQueueFamily(nint candidate)
    {
        uint count = 0;
        vkGetPhysicalDeviceQueueFamilyProperties(candidate, &count, null);
        var families = new QueueFamilyProperties[count];
        fixed (QueueFamilyProperties* first = families)
            vkGetPhysicalDeviceQueueFamilyProperties(
                candidate, &count, first);

        for (uint family = 0; family < count; family++)
        {
            uint canPresent;
            Check(vkGetPhysicalDeviceSurfaceSupportKHR(
                candidate, family, surface, &canPresent));
            bool canDraw = families[family].queueFlags
                .HasFlag(QueueFlags.Graphics);
            if (canDraw && canPresent != 0) return family;
        }
        return null;
    }

    nint CreateDevice()
    {
        float priority = 1;
        var queueInfo = new DeviceQueueCreateInfo
        {
            queueFamilyIndex = queueFamily,
            queueCount       = 1,
            pQueuePriorities = &priority,
        };
        var rendering = new PhysicalDeviceDynamicRenderingFeatures
        {
            dynamicRendering = 1,
        };
        // VkPhysicalDeviceFeatures to 55 przełączników; potrzebne są dwa.
        const int count = 55, compressedTextures = 22, textureArrays = 34;
        uint* features = stackalloc uint[count];
        vkGetPhysicalDeviceFeatures(gpu, features);
        knowsBlocks = features[compressedTextures] != 0;
        new Span<uint>(features, count).Clear();
        features[compressedTextures] = knowsBlocks ? 1u : 0;
        features[textureArrays] = 1;
        fixed (byte* swapchainExtension = "VK_KHR_swapchain"u8)
        {
            byte* extension = swapchainExtension;
            var info = new DeviceCreateInfo
            {
                pNext                   = &rendering,
                pEnabledFeatures        = features,
                queueCreateInfoCount    = 1,
                pQueueCreateInfos       = &queueInfo,
                enabledExtensionCount   = 1,
                ppEnabledExtensionNames = &extension,
            };
            nint created;
            Check(vkCreateDevice(gpu, &info, null, &created));
            return created;
        }
    }

    nint GetQueue()
    {
        nint found;
        vkGetDeviceQueue(device, queueFamily, 0, &found);
        return found;
    }

    SurfaceFormat PickSurfaceFormat()
    {
        uint count = 0;
        Check(vkGetPhysicalDeviceSurfaceFormatsKHR(
            gpu, surface, &count, null));
        var list = new SurfaceFormat[count];
        fixed (SurfaceFormat* first = list)
            Check(vkGetPhysicalDeviceSurfaceFormatsKHR(
                gpu, surface, &count, first));

        // Shadery oddają kolor liniowy, więc ekran sam musi umieć sRGB.
        foreach (SurfaceFormat candidate in list)
        {
            bool srgb = candidate.format
                is Format.B8G8R8A8Srgb or Format.R8G8B8A8Srgb;
            if (srgb && candidate.colorSpace == ColorSpace.SrgbNonlinear)
                return candidate;
        }
        throw new NotSupportedException(
            "The display does not support an sRGB format.");
    }
}
