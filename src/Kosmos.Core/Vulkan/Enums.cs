// Stałe Vulkana używane przez Renderer. Nazwy jak w vulkan_core.h, bez
// przedrostków VK_, a wartości wzięte stamtąd.
namespace Kosmos.Vulkan;

/// <summary>Odpowiedź funkcji; ujemne to błędy.</summary>
enum Result : int
{
    Success = 0,
    NotReady = 1,
    Suboptimal = 1000001003,
    OutOfDate = -1000001004,
    OutOfHostMemory = -1,
    OutOfDeviceMemory = -2,
    InitializationFailed = -3,
    DeviceLost = -4,
    ExtensionNotPresent = -7,
    IncompatibleDriver = -9,
    SurfaceLost = -1000000000,
}

enum StructureType : uint
{
    ApplicationInfo = 0,
    InstanceCreateInfo = 1,
    DeviceQueueCreateInfo = 2,
    DeviceCreateInfo = 3,
    SubmitInfo = 4,
    MemoryAllocateInfo = 5,
    FenceCreateInfo = 8,
    SemaphoreCreateInfo = 9,
    QueryPoolCreateInfo = 11,
    BufferCreateInfo = 12,
    ImageCreateInfo = 14,
    ImageViewCreateInfo = 15,
    ShaderModuleCreateInfo = 16,
    PipelineShaderStageCreateInfo = 18,
    PipelineVertexInputStateCreateInfo = 19,
    PipelineInputAssemblyStateCreateInfo = 20,
    PipelineViewportStateCreateInfo = 22,
    PipelineRasterizationStateCreateInfo = 23,
    PipelineMultisampleStateCreateInfo = 24,
    PipelineDepthStencilStateCreateInfo = 25,
    PipelineColorBlendStateCreateInfo = 26,
    PipelineDynamicStateCreateInfo = 27,
    GraphicsPipelineCreateInfo = 28,
    PipelineLayoutCreateInfo = 30,
    SamplerCreateInfo = 31,
    DescriptorSetLayoutCreateInfo = 32,
    DescriptorPoolCreateInfo = 33,
    DescriptorSetAllocateInfo = 34,
    WriteDescriptorSet = 35,
    CommandPoolCreateInfo = 39,
    CommandBufferAllocateInfo = 40,
    CommandBufferBeginInfo = 42,
    ImageMemoryBarrier = 45,
    MemoryBarrier = 46,
    SwapchainCreateInfo = 1000001000,
    PresentInfo = 1000001001,
    RenderingInfo = 1000044000,
    RenderingAttachmentInfo = 1000044001,
    PipelineRenderingCreateInfo = 1000044002,
    PhysicalDeviceDynamicRenderingFeatures = 1000044003,
}

enum Format : uint
{
    R8G8B8A8Unorm = 37,
    R8G8B8A8Srgb = 43,
    B8G8R8A8Srgb = 50,
    R16Unorm = 70,
    R16G16Sfloat = 83,
    R16G16B16A16Unorm = 91,
    R16G16B16A16Sfloat = 97,
    D32Sfloat = 126,
    Bc1RgbSrgb = 132,
    Bc3RgbaUnorm = 137,
}

enum ColorSpace : uint
{
    SrgbNonlinear = 0,
}

enum ImageLayout : uint
{
    Undefined = 0,
    ColorAttachment = 2,
    DepthAttachment = 3,
    ShaderReadOnly = 5,
    TransferSource = 6,
    TransferDestination = 7,
    PresentSource = 1000001002,
}

[Flags]
enum PipelineStages : uint
{
    TopOfPipe = 0x1,
    VertexInput = 0x4,
    VertexShader = 0x8,
    FragmentShader = 0x80,
    DepthTests = 0x300,         // wczesny i późny
    ColorAttachmentOutput = 0x400,
    Transfer = 0x1000,
    BottomOfPipe = 0x2000,
}

[Flags]
enum AccessFlags : uint
{
    None = 0,
    IndexRead = 0x2,
    ShaderRead = 0x20,
    ColorAttachmentWrite = 0x100,
    DepthAttachmentWrite = 0x400,
    TransferRead = 0x800,
    TransferWrite = 0x1000,
}

[Flags]
enum ShaderStages : uint
{
    Vertex = 0x1,
    Fragment = 0x10,
}

enum DescriptorType : uint
{
    CombinedImageSampler = 1,
    UniformBuffer = 6,
    StorageBuffer = 7,
}

[Flags]
enum BufferUsage : uint
{
    TransferSource = 0x1,
    TransferDestination = 0x2,
    UniformBuffer = 0x10,
    StorageBuffer = 0x20,
    IndexBuffer = 0x40,
}

[Flags]
enum ImageUsage : uint
{
    TransferSource = 0x1,
    TransferDestination = 0x2,
    Sampled = 0x4,
    ColorAttachment = 0x10,
    DepthAttachment = 0x20,
    Transient = 0x40,           // nigdy nie trafia do pamięci
}

[Flags]
enum ImageAspect : uint
{
    Color = 0x1,
    Depth = 0x2,
}

[Flags]
enum MemoryProperties : uint
{
    DeviceLocal = 0x1,
    HostVisible = 0x2,
    HostCoherent = 0x4,
}

[Flags]
enum QueueFlags : uint
{
    Graphics = 0x1,
}

enum ImageType : uint
{
    Type2D = 1,
    Type3D = 2,
}

enum ImageViewType : uint
{
    Type2D = 1,
    Type3D = 2,
    Cube = 3,
    Type2DArray = 5,
}

enum Filter : uint
{
    Nearest = 0,
    Linear = 1,
}

enum SamplerAddressMode : uint
{
    Repeat = 0,
    ClampToEdge = 2,
}

enum QueryType : uint
{
    Timestamp = 2,
}

[Flags]
enum QueryResults : uint
{
    Bits64 = 0x1,
}

enum PrimitiveTopology : uint
{
    LineStrip = 2,
    TriangleList = 3,
    TriangleStrip = 4,
}

enum CompareOp : uint
{
    LessOrEqual = 3,
    GreaterOrEqual = 6,
}

enum ResolveMode : uint
{
    None = 0,
    Average = 2,
}

enum BlendFactor : uint
{
    Zero = 0,
    One = 1,
    SourceAlpha = 6,
    OneMinusSourceAlpha = 7,
}

[Flags]
enum ColorComponents : uint
{
    All = 0xF,
}

enum DynamicState : uint
{
    Viewport = 0,
    Scissor = 1,
}

enum AttachmentLoadOp : uint
{
    Load = 0,
    Clear = 1,
    DontCare = 2,
}

enum AttachmentStoreOp : uint
{
    Store = 0,
    DontCare = 1,
}

enum PresentMode : uint
{
    Immediate = 0,
    Mailbox = 1,
    Fifo = 2,
}

[Flags]
enum CompositeAlpha : uint
{
    Opaque = 0x1,
}

[Flags]
enum CommandPoolFlags : uint
{
    ResetCommandBuffer = 0x2,
}

[Flags]
enum CommandBufferUsage : uint
{
    OneTimeSubmit = 0x1,
}

[Flags]
enum FenceFlags : uint
{
    None = 0,
    Signaled = 0x1,
}

enum PhysicalDeviceType : uint
{
    IntegratedGpu = 1,
    DiscreteGpu = 2,
}
