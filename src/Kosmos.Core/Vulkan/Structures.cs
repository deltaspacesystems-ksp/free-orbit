// Pola muszą istnieć ze względu na układ struktur w C, nawet nieużywane.
#pragma warning disable CS0169, CS0414, CS0649

// Struktury Vulkana używane przez Renderer. Nazwy i kolejność pól jak
// w vulkan_core.h, bez przedrostka Vk i końcówki KHR. Struktury z polem sType
// trzeba tworzyć przez new(), wtedy sType ustawia się samo.
namespace Kosmos.Vulkan;

unsafe struct Extent2D
{
    public uint width;
    public uint height;
}

unsafe struct Extent3D
{
    public uint width;
    public uint height;
    public uint depth;
}

unsafe struct Offset2D
{
    public int x;
    public int y;
}

unsafe struct Offset3D
{
    public int x;
    public int y;
    public int z;
}

unsafe struct Rect2D
{
    public Offset2D offset;
    public Extent2D extent;
}

unsafe struct Viewport
{
    public float x;
    public float y;
    public float width;
    public float height;
    public float minDepth;
    public float maxDepth;
}

unsafe struct ApplicationInfo()
{
    readonly StructureType sType = StructureType.ApplicationInfo;
    public void* pNext;
    public byte* pApplicationName;
    public uint applicationVersion;
    public byte* pEngineName;
    public uint engineVersion;
    public uint apiVersion;
}

unsafe struct InstanceCreateInfo()
{
    readonly StructureType sType = StructureType.InstanceCreateInfo;
    public void* pNext;
    public uint flags;
    public ApplicationInfo* pApplicationInfo;
    public uint enabledLayerCount;
    public byte** ppEnabledLayerNames;
    public uint enabledExtensionCount;
    public byte** ppEnabledExtensionNames;
}

unsafe struct QueueFamilyProperties
{
    public QueueFlags queueFlags;
    public uint queueCount;
    public uint timestampValidBits;
    public Extent3D minImageTransferGranularity;
}

unsafe struct DeviceQueueCreateInfo()
{
    readonly StructureType sType = StructureType.DeviceQueueCreateInfo;
    public void* pNext;
    public uint flags;
    public uint queueFamilyIndex;
    public uint queueCount;
    public float* pQueuePriorities;
}

unsafe struct PhysicalDeviceDynamicRenderingFeatures()
{
    readonly StructureType sType =
        StructureType.PhysicalDeviceDynamicRenderingFeatures;
    public void* pNext;
    public uint dynamicRendering;
}

unsafe struct DeviceCreateInfo()
{
    readonly StructureType sType = StructureType.DeviceCreateInfo;
    public void* pNext;
    public uint flags;
    public uint queueCreateInfoCount;
    public DeviceQueueCreateInfo* pQueueCreateInfos;
    public uint enabledLayerCount;
    public byte** ppEnabledLayerNames;
    public uint enabledExtensionCount;
    public byte** ppEnabledExtensionNames;
    public void* pEnabledFeatures;
}

unsafe struct SurfaceCapabilities
{
    public uint minImageCount;
    public uint maxImageCount;
    public Extent2D currentExtent;
    public Extent2D minImageExtent;
    public Extent2D maxImageExtent;
    public uint maxImageArrayLayers;
    public uint supportedTransforms;
    public uint currentTransform;
    public uint supportedCompositeAlpha;
    public uint supportedUsageFlags;
}

unsafe struct SurfaceFormat
{
    public Format format;
    public ColorSpace colorSpace;
}

unsafe struct SwapchainCreateInfo()
{
    readonly StructureType sType = StructureType.SwapchainCreateInfo;
    public void* pNext;
    public uint flags;
    public ulong surface;
    public uint minImageCount;
    public Format imageFormat;
    public ColorSpace imageColorSpace;
    public Extent2D imageExtent;
    public uint imageArrayLayers;
    public ImageUsage imageUsage;
    public uint imageSharingMode;
    public uint queueFamilyIndexCount;
    public uint* pQueueFamilyIndices;
    public uint preTransform;
    public CompositeAlpha compositeAlpha;
    public PresentMode presentMode;
    public uint clipped;
    public ulong oldSwapchain;
}

unsafe struct ImageSubresourceRange
{
    public ImageAspect aspectMask;
    public uint baseMipLevel;
    public uint levelCount;
    public uint baseArrayLayer;
    public uint layerCount;
}

unsafe struct ImageSubresourceLayers
{
    public ImageAspect aspectMask;
    public uint mipLevel;
    public uint baseArrayLayer;
    public uint layerCount;
}

unsafe struct ImageCreateInfo()
{
    readonly StructureType sType = StructureType.ImageCreateInfo;
    public void* pNext;
    public uint flags;
    public ImageType imageType;
    public Format format;
    public Extent3D extent;
    public uint mipLevels;
    public uint arrayLayers;
    public uint samples;
    public uint tiling;
    public ImageUsage usage;
    public uint sharingMode;
    public uint queueFamilyIndexCount;
    public uint* pQueueFamilyIndices;
    public ImageLayout initialLayout;
}

unsafe struct ImageViewCreateInfo()
{
    readonly StructureType sType = StructureType.ImageViewCreateInfo;
    public void* pNext;
    public uint flags;
    public ulong image;
    public ImageViewType viewType;
    public Format format;
    public uint swizzleR;
    public uint swizzleG;
    public uint swizzleB;
    public uint swizzleA;
    public ImageSubresourceRange subresourceRange;
}

unsafe struct SamplerCreateInfo()
{
    readonly StructureType sType = StructureType.SamplerCreateInfo;
    public void* pNext;
    public uint flags;
    public Filter magFilter;
    public Filter minFilter;
    public uint mipmapMode;
    public SamplerAddressMode addressModeU;
    public SamplerAddressMode addressModeV;
    public SamplerAddressMode addressModeW;
    public float mipLodBias;
    public uint anisotropyEnable;
    public float maxAnisotropy;
    public uint compareEnable;
    public uint compareOp;
    public float minLod;
    public float maxLod;
    public uint borderColor;
    public uint unnormalizedCoordinates;
}

unsafe struct BufferCreateInfo()
{
    readonly StructureType sType = StructureType.BufferCreateInfo;
    public void* pNext;
    public uint flags;
    public ulong size;
    public BufferUsage usage;
    public uint sharingMode;
    public uint queueFamilyIndexCount;
    public uint* pQueueFamilyIndices;
}

unsafe struct MemoryRequirements
{
    public ulong size;
    public ulong alignment;
    public uint memoryTypeBits;
}

unsafe struct MemoryAllocateInfo()
{
    readonly StructureType sType = StructureType.MemoryAllocateInfo;
    public void* pNext;
    public ulong allocationSize;
    public uint memoryTypeIndex;
}

unsafe struct BufferImageCopy
{
    public ulong bufferOffset;
    public uint bufferRowLength;
    public uint bufferImageHeight;
    public ImageSubresourceLayers imageSubresource;
    public Offset3D imageOffset;
    public Extent3D imageExtent;
}

unsafe struct DescriptorSetLayoutBinding
{
    public uint binding;
    public DescriptorType descriptorType;
    public uint descriptorCount;
    public ShaderStages stageFlags;
    public void* pImmutableSamplers;
}

unsafe struct DescriptorSetLayoutCreateInfo()
{
    readonly StructureType sType = StructureType.DescriptorSetLayoutCreateInfo;
    public void* pNext;
    public uint flags;
    public uint bindingCount;
    public DescriptorSetLayoutBinding* pBindings;
}

unsafe struct DescriptorPoolSize
{
    public DescriptorType type;
    public uint descriptorCount;
}

unsafe struct DescriptorPoolCreateInfo()
{
    readonly StructureType sType = StructureType.DescriptorPoolCreateInfo;
    public void* pNext;
    public uint flags;
    public uint maxSets;
    public uint poolSizeCount;
    public DescriptorPoolSize* pPoolSizes;
}

unsafe struct DescriptorSetAllocateInfo()
{
    readonly StructureType sType = StructureType.DescriptorSetAllocateInfo;
    public void* pNext;
    public ulong descriptorPool;
    public uint descriptorSetCount;
    public ulong* pSetLayouts;
}

unsafe struct DescriptorBufferInfo
{
    public ulong buffer;
    public ulong offset;
    public ulong range;
}

unsafe struct DescriptorImageInfo
{
    public ulong sampler;
    public ulong imageView;
    public ImageLayout imageLayout;
}

unsafe struct WriteDescriptorSet()
{
    readonly StructureType sType = StructureType.WriteDescriptorSet;
    public void* pNext;
    public ulong dstSet;
    public uint dstBinding;
    public uint dstArrayElement;
    public uint descriptorCount;
    public DescriptorType descriptorType;
    public DescriptorImageInfo* pImageInfo;
    public DescriptorBufferInfo* pBufferInfo;
    public void* pTexelBufferView;
}

unsafe struct PushConstantRange
{
    public ShaderStages stageFlags;
    public uint offset;
    public uint size;
}

unsafe struct PipelineLayoutCreateInfo()
{
    readonly StructureType sType = StructureType.PipelineLayoutCreateInfo;
    public void* pNext;
    public uint flags;
    public uint setLayoutCount;
    public ulong* pSetLayouts;
    public uint pushConstantRangeCount;
    public PushConstantRange* pPushConstantRanges;
}

unsafe struct ShaderModuleCreateInfo()
{
    readonly StructureType sType = StructureType.ShaderModuleCreateInfo;
    public void* pNext;
    public uint flags;
    public nuint codeSize;
    public void* pCode;
}

unsafe struct PipelineShaderStageCreateInfo()
{
    readonly StructureType sType = StructureType.PipelineShaderStageCreateInfo;
    public void* pNext;
    public uint flags;
    public ShaderStages stage;
    public ulong module;
    public byte* pName;
    public void* pSpecializationInfo;
}

unsafe struct PipelineVertexInputStateCreateInfo()
{
    readonly StructureType sType =
        StructureType.PipelineVertexInputStateCreateInfo;
    public void* pNext;
    public uint flags;
    public uint vertexBindingDescriptionCount;
    public void* pVertexBindingDescriptions;
    public uint vertexAttributeDescriptionCount;
    public void* pVertexAttributeDescriptions;
}

unsafe struct PipelineInputAssemblyStateCreateInfo()
{
    readonly StructureType sType =
        StructureType.PipelineInputAssemblyStateCreateInfo;
    public void* pNext;
    public uint flags;
    public PrimitiveTopology topology;
    public uint primitiveRestartEnable;
}

unsafe struct PipelineViewportStateCreateInfo()
{
    readonly StructureType sType =
        StructureType.PipelineViewportStateCreateInfo;
    public void* pNext;
    public uint flags;
    public uint viewportCount;
    public Viewport* pViewports;
    public uint scissorCount;
    public Rect2D* pScissors;
}

unsafe struct PipelineRasterizationStateCreateInfo()
{
    readonly StructureType sType =
        StructureType.PipelineRasterizationStateCreateInfo;
    public void* pNext;
    public uint flags;
    public uint depthClampEnable;
    public uint rasterizerDiscardEnable;
    public uint polygonMode;
    public uint cullMode;
    public uint frontFace;
    public uint depthBiasEnable;
    public float depthBiasConstantFactor;
    public float depthBiasClamp;
    public float depthBiasSlopeFactor;
    public float lineWidth;
}

unsafe struct PipelineMultisampleStateCreateInfo()
{
    readonly StructureType sType =
        StructureType.PipelineMultisampleStateCreateInfo;
    public void* pNext;
    public uint flags;
    public uint rasterizationSamples;
    public uint sampleShadingEnable;
    public float minSampleShading;
    public uint* pSampleMask;
    public uint alphaToCoverageEnable;
    public uint alphaToOneEnable;
}

unsafe struct PipelineDepthStencilStateCreateInfo()
{
    readonly StructureType sType =
        StructureType.PipelineDepthStencilStateCreateInfo;
    public void* pNext;
    public uint flags;
    public uint depthTestEnable;
    public uint depthWriteEnable;
    public CompareOp depthCompareOp;
    public uint depthBoundsTestEnable;
    public uint stencilTestEnable;
    // Dwa VkStencilOpState po siedem uint; szablonu nie używamy.
    fixed uint stencil[14];
    public float minDepthBounds;
    public float maxDepthBounds;
}

unsafe struct BufferCopy
{
    public ulong srcOffset;
    public ulong dstOffset;
    public ulong size;
}

unsafe struct PipelineColorBlendAttachmentState
{
    public uint blendEnable;
    public BlendFactor srcColorBlendFactor;
    public BlendFactor dstColorBlendFactor;
    public uint colorBlendOp;
    public BlendFactor srcAlphaBlendFactor;
    public BlendFactor dstAlphaBlendFactor;
    public uint alphaBlendOp;
    public ColorComponents colorWriteMask;
}

unsafe struct PipelineColorBlendStateCreateInfo()
{
    readonly StructureType sType =
        StructureType.PipelineColorBlendStateCreateInfo;
    public void* pNext;
    public uint flags;
    public uint logicOpEnable;
    public uint logicOp;
    public uint attachmentCount;
    public PipelineColorBlendAttachmentState* pAttachments;
    public float blendConstantR;
    public float blendConstantG;
    public float blendConstantB;
    public float blendConstantA;
}

unsafe struct PipelineDynamicStateCreateInfo()
{
    readonly StructureType sType = StructureType.PipelineDynamicStateCreateInfo;
    public void* pNext;
    public uint flags;
    public uint dynamicStateCount;
    public DynamicState* pDynamicStates;
}

unsafe struct PipelineRenderingCreateInfo()
{
    readonly StructureType sType = StructureType.PipelineRenderingCreateInfo;
    public void* pNext;
    public uint viewMask;
    public uint colorAttachmentCount;
    public Format* pColorAttachmentFormats;
    public Format depthAttachmentFormat;
    public Format stencilAttachmentFormat;
}

unsafe struct GraphicsPipelineCreateInfo()
{
    readonly StructureType sType = StructureType.GraphicsPipelineCreateInfo;
    public void* pNext;
    public uint flags;
    public uint stageCount;
    public PipelineShaderStageCreateInfo* pStages;
    public PipelineVertexInputStateCreateInfo* pVertexInputState;
    public PipelineInputAssemblyStateCreateInfo* pInputAssemblyState;
    public void* pTessellationState;
    public PipelineViewportStateCreateInfo* pViewportState;
    public PipelineRasterizationStateCreateInfo* pRasterizationState;
    public PipelineMultisampleStateCreateInfo* pMultisampleState;
    public void* pDepthStencilState;
    public PipelineColorBlendStateCreateInfo* pColorBlendState;
    public PipelineDynamicStateCreateInfo* pDynamicState;
    public ulong layout;
    public ulong renderPass;
    public uint subpass;
    public ulong basePipelineHandle;
    public int basePipelineIndex;
}

unsafe struct CommandPoolCreateInfo()
{
    readonly StructureType sType = StructureType.CommandPoolCreateInfo;
    public void* pNext;
    public CommandPoolFlags flags;
    public uint queueFamilyIndex;
}

unsafe struct CommandBufferAllocateInfo()
{
    readonly StructureType sType = StructureType.CommandBufferAllocateInfo;
    public void* pNext;
    public ulong commandPool;
    public uint level;
    public uint commandBufferCount;
}

unsafe struct CommandBufferBeginInfo()
{
    readonly StructureType sType = StructureType.CommandBufferBeginInfo;
    public void* pNext;
    public CommandBufferUsage flags;
    public void* pInheritanceInfo;
}

unsafe struct SemaphoreCreateInfo()
{
    readonly StructureType sType = StructureType.SemaphoreCreateInfo;
    public void* pNext;
    public uint flags;
}

unsafe struct QueryPoolCreateInfo()
{
    readonly StructureType sType = StructureType.QueryPoolCreateInfo;
    public void* pNext;
    public uint flags;
    public QueryType queryType;
    public uint queryCount;
    public uint pipelineStatistics;
}

unsafe struct FenceCreateInfo()
{
    readonly StructureType sType = StructureType.FenceCreateInfo;
    public void* pNext;
    public FenceFlags flags;
}

unsafe struct MemoryBarrier()
{
    readonly StructureType sType = StructureType.MemoryBarrier;
    public void* pNext;
    public AccessFlags srcAccessMask;
    public AccessFlags dstAccessMask;
}

unsafe struct ImageMemoryBarrier()
{
    readonly StructureType sType = StructureType.ImageMemoryBarrier;
    public void* pNext;
    public AccessFlags srcAccessMask;
    public AccessFlags dstAccessMask;
    public ImageLayout oldLayout;
    public ImageLayout newLayout;
    public uint srcQueueFamilyIndex;
    public uint dstQueueFamilyIndex;
    public ulong image;
    public ImageSubresourceRange subresourceRange;
}

unsafe struct RenderingAttachmentInfo()
{
    readonly StructureType sType = StructureType.RenderingAttachmentInfo;
    public void* pNext;
    public ulong imageView;
    public ImageLayout imageLayout;
    public ResolveMode resolveMode;
    public ulong resolveImageView;
    public ImageLayout resolveImageLayout;
    public AttachmentLoadOp loadOp;
    public AttachmentStoreOp storeOp;
    public float clearR;
    public float clearG;
    public float clearB;
    public float clearA;
}

unsafe struct RenderingInfo()
{
    readonly StructureType sType = StructureType.RenderingInfo;
    public void* pNext;
    public uint flags;
    public Rect2D renderArea;
    public uint layerCount;
    public uint viewMask;
    public uint colorAttachmentCount;
    public RenderingAttachmentInfo* pColorAttachments;
    public RenderingAttachmentInfo* pDepthAttachment;
    public RenderingAttachmentInfo* pStencilAttachment;
}

unsafe struct SubmitInfo()
{
    readonly StructureType sType = StructureType.SubmitInfo;
    public void* pNext;
    public uint waitSemaphoreCount;
    public ulong* pWaitSemaphores;
    public PipelineStages* pWaitDstStageMask;
    public uint commandBufferCount;
    public nint* pCommandBuffers;
    public uint signalSemaphoreCount;
    public ulong* pSignalSemaphores;
}

unsafe struct PresentInfo()
{
    readonly StructureType sType = StructureType.PresentInfo;
    public void* pNext;
    public uint waitSemaphoreCount;
    public ulong* pWaitSemaphores;
    public uint swapchainCount;
    public ulong* pSwapchains;
    public uint* pImageIndices;
    public Result* pResults;
}
