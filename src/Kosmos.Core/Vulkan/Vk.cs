using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: DisableRuntimeMarshalling]

namespace Kosmos.Vulkan;

/// <summary>
/// Własne wiązania Vulkana 1.3: tylko to, czego używa Renderer.
/// </summary>
static unsafe class Vk
{
    // Na iOS te same funkcje ma dostarczyć MoltenVK dołączony statycznie.
    const string Library = "vulkan-1";

    /// <summary>VK_API_VERSION_1_3.</summary>
    public const uint Version13 = (1u << 22) | (3u << 12);

    [DllImport(Library)]
    public static extern Result vkCreateInstance(
        InstanceCreateInfo* createInfo, void* allocator, nint* instance);

    [DllImport(Library)]
    public static extern void vkDestroyInstance(nint instance, void* allocator);

    [DllImport(Library)]
    public static extern Result vkEnumeratePhysicalDevices(
        nint instance, uint* count, nint* devices);

    [DllImport(Library)]
    public static extern void vkGetPhysicalDeviceFeatures(
        nint physicalDevice, uint* features);

    [DllImport(Library)]
    public static extern void vkGetPhysicalDeviceProperties(
        nint physicalDevice, byte* properties);

    [DllImport(Library)]
    public static extern void vkGetPhysicalDeviceQueueFamilyProperties(
        nint physicalDevice, uint* count, QueueFamilyProperties* families);

    [DllImport(Library)]
    public static extern Result vkGetPhysicalDeviceSurfaceSupportKHR(
        nint physicalDevice, uint family, ulong surface, uint* supported);

    [DllImport(Library)]
    public static extern Result vkGetPhysicalDeviceSurfaceCapabilitiesKHR(
        nint physicalDevice, ulong surface, SurfaceCapabilities* caps);

    [DllImport(Library)]
    public static extern Result vkGetPhysicalDeviceSurfaceFormatsKHR(
        nint physicalDevice,
        ulong surface,
        uint* count,
        SurfaceFormat* formats);

    [DllImport(Library)]
    public static extern void vkDestroySurfaceKHR(
        nint instance, ulong surface, void* allocator);

    [DllImport(Library)]
    public static extern Result vkCreateDevice(
        nint physicalDevice,
        DeviceCreateInfo* createInfo,
        void* allocator,
        nint* device);

    [DllImport(Library)]
    public static extern void vkDestroyDevice(nint device, void* allocator);

    [DllImport(Library)]
    public static extern Result vkDeviceWaitIdle(nint device);

    [DllImport(Library)]
    public static extern void vkGetDeviceQueue(
        nint device, uint family, uint queueIndex, nint* queue);

    [DllImport(Library)]
    public static extern Result vkCreateSwapchainKHR(
        nint device,
        SwapchainCreateInfo* createInfo,
        void* allocator,
        ulong* swapchain);

    [DllImport(Library)]
    public static extern void vkDestroySwapchainKHR(
        nint device, ulong swapchain, void* allocator);

    [DllImport(Library)]
    public static extern Result vkGetSwapchainImagesKHR(
        nint device, ulong swapchain, uint* count, ulong* images);

    [DllImport(Library)]
    public static extern Result vkAcquireNextImageKHR(
        nint device,
        ulong swapchain,
        ulong timeout,
        ulong semaphore,
        ulong fence,
        uint* imageIndex);

    [DllImport(Library)]
    public static extern Result vkQueuePresentKHR(
        nint queue, PresentInfo* info);

    [DllImport(Library)]
    public static extern Result vkQueueSubmit(
        nint queue, uint count, SubmitInfo* info, ulong fence);

    [DllImport(Library)]
    public static extern Result vkCreateImageView(
        nint device,
        ImageViewCreateInfo* createInfo,
        void* allocator,
        ulong* view);

    [DllImport(Library)]
    public static extern void vkDestroyImageView(
        nint device, ulong view, void* allocator);

    [DllImport(Library)]
    public static extern Result vkCreateShaderModule(
        nint device,
        ShaderModuleCreateInfo* createInfo,
        void* allocator,
        ulong* module);

    [DllImport(Library)]
    public static extern void vkDestroyShaderModule(
        nint device, ulong module, void* allocator);

    [DllImport(Library)]
    public static extern Result vkCreatePipelineLayout(
        nint device,
        PipelineLayoutCreateInfo* createInfo,
        void* allocator,
        ulong* layout);

    [DllImport(Library)]
    public static extern void vkDestroyPipelineLayout(
        nint device, ulong layout, void* allocator);

    [DllImport(Library)]
    public static extern Result vkCreateGraphicsPipelines(
        nint device,
        ulong cache,
        uint count,
        GraphicsPipelineCreateInfo* createInfo,
        void* allocator,
        ulong* pipelines);

    [DllImport(Library)]
    public static extern void vkDestroyPipeline(
        nint device, ulong pipeline, void* allocator);

    [DllImport(Library)]
    public static extern void vkGetPhysicalDeviceMemoryProperties(
        nint physicalDevice, uint* properties);

    [DllImport(Library)]
    public static extern Result vkCreateBuffer(
        nint device,
        BufferCreateInfo* createInfo,
        void* allocator,
        ulong* buffer);

    [DllImport(Library)]
    public static extern void vkDestroyBuffer(
        nint device, ulong buffer, void* allocator);

    [DllImport(Library)]
    public static extern void vkGetBufferMemoryRequirements(
        nint device, ulong buffer, MemoryRequirements* needs);

    [DllImport(Library)]
    public static extern Result vkAllocateMemory(
        nint device, MemoryAllocateInfo* info, void* allocator, ulong* memory);

    [DllImport(Library)]
    public static extern void vkFreeMemory(
        nint device, ulong memory, void* allocator);

    [DllImport(Library)]
    public static extern Result vkBindBufferMemory(
        nint device, ulong buffer, ulong memory, ulong offset);

    [DllImport(Library)]
    public static extern Result vkMapMemory(
        nint device,
        ulong memory,
        ulong offset,
        ulong size,
        uint flags,
        void** data);

    [DllImport(Library)]
    public static extern Result vkCreateImage(
        nint device,
        ImageCreateInfo* createInfo,
        void* allocator,
        ulong* image);

    [DllImport(Library)]
    public static extern void vkDestroyImage(
        nint device, ulong image, void* allocator);

    [DllImport(Library)]
    public static extern void vkGetImageMemoryRequirements(
        nint device, ulong image, MemoryRequirements* needs);

    [DllImport(Library)]
    public static extern Result vkBindImageMemory(
        nint device, ulong image, ulong memory, ulong offset);

    [DllImport(Library)]
    public static extern Result vkCreateSampler(
        nint device,
        SamplerCreateInfo* createInfo,
        void* allocator,
        ulong* sampler);

    [DllImport(Library)]
    public static extern void vkDestroySampler(
        nint device, ulong sampler, void* allocator);

    [DllImport(Library)]
    public static extern void vkCmdCopyBufferToImage(
        nint commandBuffer,
        ulong buffer,
        ulong image,
        ImageLayout layout,
        uint count,
        BufferImageCopy* regions);

    [DllImport(Library)]
    public static extern void vkCmdCopyImageToBuffer(
        nint commandBuffer,
        ulong image,
        ImageLayout layout,
        ulong buffer,
        uint count,
        BufferImageCopy* regions);

    [DllImport(Library)]
    public static extern Result vkCreateDescriptorSetLayout(
        nint device,
        DescriptorSetLayoutCreateInfo* createInfo,
        void* allocator,
        ulong* layout);

    [DllImport(Library)]
    public static extern void vkDestroyDescriptorSetLayout(
        nint device, ulong layout, void* allocator);

    [DllImport(Library)]
    public static extern Result vkCreateDescriptorPool(
        nint device,
        DescriptorPoolCreateInfo* createInfo,
        void* allocator,
        ulong* pool);

    [DllImport(Library)]
    public static extern void vkDestroyDescriptorPool(
        nint device, ulong pool, void* allocator);

    [DllImport(Library)]
    public static extern Result vkAllocateDescriptorSets(
        nint device, DescriptorSetAllocateInfo* info, ulong* sets);

    [DllImport(Library)]
    public static extern void vkUpdateDescriptorSets(
        nint device,
        uint writes,
        WriteDescriptorSet* write,
        uint copies,
        void* copy);

    [DllImport(Library)]
    public static extern void vkCmdBindDescriptorSets(
        nint commandBuffer,
        uint bindPoint,
        ulong layout,
        uint first,
        uint count,
        ulong* sets,
        uint offsetCount,
        uint* offsets);

    [DllImport(Library)]
    public static extern Result vkCreateCommandPool(
        nint device,
        CommandPoolCreateInfo* createInfo,
        void* allocator,
        ulong* pool);

    [DllImport(Library)]
    public static extern void vkDestroyCommandPool(
        nint device, ulong pool, void* allocator);

    [DllImport(Library)]
    public static extern Result vkAllocateCommandBuffers(
        nint device, CommandBufferAllocateInfo* info, nint* buffers);

    [DllImport(Library)]
    public static extern Result vkCreateSemaphore(
        nint device,
        SemaphoreCreateInfo* createInfo,
        void* allocator,
        ulong* semaphore);

    [DllImport(Library)]
    public static extern void vkDestroySemaphore(
        nint device, ulong semaphore, void* allocator);

    [DllImport(Library)]
    public static extern Result vkCreateFence(
        nint device,
        FenceCreateInfo* createInfo,
        void* allocator,
        ulong* fence);

    [DllImport(Library)]
    public static extern void vkDestroyFence(
        nint device, ulong fence, void* allocator);

    [DllImport(Library)]
    public static extern Result vkWaitForFences(
        nint device, uint count, ulong* fences, uint all, ulong timeout);

    [DllImport(Library)]
    public static extern Result vkResetFences(
        nint device, uint count, ulong* fences);

    [DllImport(Library)]
    public static extern Result vkBeginCommandBuffer(
        nint commandBuffer, CommandBufferBeginInfo* info);

    [DllImport(Library)]
    public static extern Result vkEndCommandBuffer(nint commandBuffer);

    [DllImport(Library)]
    public static extern void vkCmdPipelineBarrier(
        nint commandBuffer,
        PipelineStages sourceStages,
        PipelineStages destinationStages,
        uint flags,
        uint memoryBarrierCount,
        void* memoryBarriers,
        uint bufferBarrierCount,
        void* bufferBarriers,
        uint imageBarrierCount,
        ImageMemoryBarrier* imageBarriers);

    [DllImport(Library)]
    public static extern void vkCmdBeginRendering(
        nint commandBuffer, RenderingInfo* info);

    [DllImport(Library)]
    public static extern void vkCmdEndRendering(nint commandBuffer);

    [DllImport(Library)]
    public static extern void vkCmdSetViewport(
        nint commandBuffer, uint first, uint count, Viewport* viewports);

    [DllImport(Library)]
    public static extern void vkCmdSetScissor(
        nint commandBuffer, uint first, uint count, Rect2D* rects);

    [DllImport(Library)]
    public static extern void vkCmdBindPipeline(
        nint commandBuffer, uint bindPoint, ulong pipeline);

    [DllImport(Library)]
    public static extern void vkCmdPushConstants(
        nint commandBuffer,
        ulong layout,
        ShaderStages stages,
        uint offset,
        uint size,
        void* data);

    [DllImport(Library)]
    public static extern void vkCmdDraw(
        nint commandBuffer,
        uint vertices,
        uint instances,
        uint firstVertex,
        uint firstInstance);

    [DllImport(Library)]
    public static extern void vkCmdDrawIndexed(
        nint commandBuffer,
        uint indices,
        uint instances,
        uint firstIndex,
        int vertexOffset,
        uint firstInstance);

    [DllImport(Library)]
    public static extern void vkCmdBindIndexBuffer(
        nint commandBuffer, ulong buffer, ulong offset, uint indexType);

    [DllImport(Library)]
    public static extern void vkCmdCopyBuffer(
        nint commandBuffer,
        ulong source,
        ulong destination,
        uint count,
        BufferCopy* regions);

    [DllImport(Library)]
    public static extern Result vkCreateQueryPool(
        nint device,
        QueryPoolCreateInfo* createInfo,
        void* allocator,
        ulong* pool);

    [DllImport(Library)]
    public static extern void vkDestroyQueryPool(
        nint device, ulong pool, void* allocator);

    [DllImport(Library)]
    public static extern Result vkGetQueryPoolResults(
        nint device,
        ulong pool,
        uint firstQuery,
        uint queryCount,
        nuint dataSize,
        void* data,
        ulong stride,
        QueryResults flags);

    [DllImport(Library)]
    public static extern void vkCmdResetQueryPool(
        nint commandBuffer, ulong pool, uint firstQuery, uint queryCount);

    [DllImport(Library)]
    public static extern void vkCmdWriteTimestamp(
        nint commandBuffer, PipelineStages stage, ulong pool, uint query);
}
