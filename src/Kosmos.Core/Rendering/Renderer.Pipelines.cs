using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

// Shadery i stały stan rysowania.
public sealed unsafe partial class Renderer
{
    ulong CreatePipelineLayout()
    {
        ulong layout = setLayout;
        var push = new PushConstantRange
        {
            stageFlags = AllStages,
            size       = PushSize,
        };
        var info = new PipelineLayoutCreateInfo
        {
            setLayoutCount         = 1,
            pSetLayouts            = &layout,
            pushConstantRangeCount = 1,
            pPushConstantRanges    = &push,
        };
        ulong created;
        Check(vkCreatePipelineLayout(device, &info, null, &created));
        return created;
    }

    // Przebieg przez cały prostokąt, do jednego albo kilku obrazów naraz.
    ulong CreatePass(string name, Format format, int outputs = 1) =>
        CreatePipeline(
            "scene", name, PrimitiveTopology.TriangleList,
            format, outputs, blend: false);

    // Prostokąty kładzione na gotowy obraz.
    ulong CreateOverlay(string name) =>
        CreatePipeline(
            name, name, PrimitiveTopology.TriangleStrip,
            surfaceFormat.format, outputs: 1, blend: true);

    ulong CreatePipeline(
        string vertexName,
        string name,
        PrimitiveTopology topology,
        Format format,
        int outputs,
        bool blend)
    {
        ulong vertex = LoadShader($"{vertexName}.vert.spv");
        ulong fragment = LoadShader($"{name}.frag.spv");
        ulong created;
        fixed (byte* main = "main"u8)
        {
            var stages = stackalloc PipelineShaderStageCreateInfo[]
            {
                new()
                {
                    stage  = ShaderStages.Vertex,
                    module = vertex,
                    pName  = main,
                },
                new()
                {
                    stage  = ShaderStages.Fragment,
                    module = fragment,
                    pName  = main,
                },
            };
            created = CreatePipeline(
                stages, topology, format, outputs, blend);
        }
        vkDestroyShaderModule(device, vertex, null);
        vkDestroyShaderModule(device, fragment, null);
        return created;
    }

    ulong CreatePipeline(
        PipelineShaderStageCreateInfo* stages,
        PrimitiveTopology topology,
        Format format,
        int outputs,
        bool blend)
    {
        // Rozmiar okna podaje Begin, więc zmiana okna nie tworzy ich od nowa.
        var dynamicStates = stackalloc DynamicState[]
        {
            DynamicState.Viewport,
            DynamicState.Scissor,
        };
        var dynamic = new PipelineDynamicStateCreateInfo
        {
            dynamicStateCount = 2,
            pDynamicStates    = dynamicStates,
        };
        var viewport = new PipelineViewportStateCreateInfo
        {
            viewportCount = 1,
            scissorCount  = 1,
        };
        var blendStates =
            stackalloc PipelineColorBlendAttachmentState[outputs];
        var formats = stackalloc Format[outputs];
        for (int i = 0; i < outputs; i++)
        {
            formats[i] = format;
            blendStates[i] = new()
            {
                blendEnable         = blend ? 1u : 0,
                srcColorBlendFactor = BlendFactor.SourceAlpha,
                dstColorBlendFactor = BlendFactor.OneMinusSourceAlpha,
                srcAlphaBlendFactor = BlendFactor.One,
                dstAlphaBlendFactor = BlendFactor.OneMinusSourceAlpha,
                colorWriteMask      = ColorComponents.All,
            };
        }
        var blending = new PipelineColorBlendStateCreateInfo
        {
            attachmentCount = (uint)outputs,
            pAttachments    = blendStates,
        };
        // Wierzchołki liczą same shadery, z numeru wierzchołka.
        var vertexInput = new PipelineVertexInputStateCreateInfo();
        var assembly = new PipelineInputAssemblyStateCreateInfo
        {
            topology = topology,
        };
        var rasterization = new PipelineRasterizationStateCreateInfo
        {
            lineWidth = 1,
        };
        var multisampling = new PipelineMultisampleStateCreateInfo
        {
            rasterizationSamples = 1,
        };
        var rendering = new PipelineRenderingCreateInfo
        {
            colorAttachmentCount    = (uint)outputs,
            pColorAttachmentFormats = formats,
        };
        var info = new GraphicsPipelineCreateInfo
        {
            pNext               = &rendering,
            stageCount          = 2,
            pStages             = stages,
            pVertexInputState   = &vertexInput,
            pInputAssemblyState = &assembly,
            pViewportState      = &viewport,
            pRasterizationState = &rasterization,
            pMultisampleState   = &multisampling,
            pColorBlendState    = &blending,
            pDynamicState       = &dynamic,
            layout              = pipelineLayout,
            basePipelineIndex   = -1,
        };
        ulong created;
        Check(vkCreateGraphicsPipelines(
            device, 0, 1, &info, null, &created));
        return created;
    }

    ulong LoadShader(string file)
    {
        using Stream stream = typeof(Renderer).Assembly
            .GetManifestResourceStream(file)
            ?? throw new FileNotFoundException(
                $"Brak shadera {file}. Uruchom shadery.ps1.");
        var code = new byte[stream.Length];
        stream.ReadExactly(code);
        fixed (byte* first = code)
        {
            var info = new ShaderModuleCreateInfo
            {
                codeSize = (nuint)code.Length,
                pCode    = first,
            };
            ulong created;
            Check(vkCreateShaderModule(device, &info, null, &created));
            return created;
        }
    }
}
