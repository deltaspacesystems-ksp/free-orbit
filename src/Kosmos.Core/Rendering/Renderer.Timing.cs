using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

// Pomiar, ile karta pracuje nad klatką.
public sealed unsafe partial class Renderer
{
    // Położenie limits.timestampPeriod w VkPhysicalDeviceProperties, bajty.
    const int TimestampPeriodOffset = 720;

    float NanosecondsPerTick()
    {
        byte* properties = stackalloc byte[1024];
        vkGetPhysicalDeviceProperties(gpu, properties);
        return *(float*)(properties + TimestampPeriodOffset);
    }

    ulong CreateTimers()
    {
        var info = new QueryPoolCreateInfo
        {
            queryType  = QueryType.Timestamp,
            queryCount = 2 * FrameCount,
        };
        ulong created;
        Check(vkCreateQueryPool(device, &info, null, &created));
        return created;
    }

    uint FirstTimer => 2 * (uint)frameIndex;

    void StartTimer(nint commands)
    {
        vkCmdResetQueryPool(commands, timers, FirstTimer, 2);
        vkCmdWriteTimestamp(
            commands, PipelineStages.TopOfPipe, timers, FirstTimer);
    }

    void StopTimer(nint commands)
    {
        vkCmdWriteTimestamp(
            commands, PipelineStages.BottomOfPipe, timers, FirstTimer + 1);
        CurrentFrame.Timed = true;
    }

    // Wołać, gdy karta skończyła już tę klatkę z poprzedniego obiegu.
    void ReadTimer()
    {
        if (!CurrentFrame.Timed) return;
        ulong* ticks = stackalloc ulong[2];
        Result result = vkGetQueryPoolResults(
            device, timers, FirstTimer, 2,
            2 * sizeof(ulong), ticks, sizeof(ulong), QueryResults.Bits64);
        // Nie każda karta umie mierzyć czas; wtedy skala się nie zmienia.
        if (result != Result.Success || ticks[1] <= ticks[0]) return;
        resolution.Measure((ticks[1] - ticks[0]) * timerPeriod / 1e6f);
    }
}
