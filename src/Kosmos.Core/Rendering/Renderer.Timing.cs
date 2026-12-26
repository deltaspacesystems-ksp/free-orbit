using Kosmos.Vulkan;
using static Kosmos.Vulkan.Vk;

namespace Kosmos.Rendering;

// Pomiar, ile karta pracuje nad klatką.
public sealed unsafe partial class Renderer
{
    // Położenie limits.timestampPeriod w VkPhysicalDeviceProperties, bajty.
    const int TimestampPeriodOffset = 720;

    // Etapy klatki w kolejności rysowania; po każdym stoi znacznik czasu.
    static readonly string[] Stages =
        ["cień", "chmury", "wygładz.", "modele", "scena", "reszta"];

    readonly float[] stageTimes = new float[Stages.Length];
    uint timersUsed;

    static uint TimersPerFrame => (uint)Stages.Length + 1;

    /// <summary>
    /// Czas każdego etapu ostatniej klatki, ms. Do porównań przed zmianą
    /// i po niej, przy stałej <see cref="KeepScale"/>.
    /// </summary>
    public string StageTimes => string.Join(
        ", ", Stages.Zip(stageTimes, (name, time) => $"{name} {time:F1}"));

    /// <summary>Wyłącza dobieranie rozdzielczości do szybkości karty.
    /// </summary>
    /// <param name="scale">Skala, 0.3 do 2.</param>
    public void KeepScale(float scale) => resolution.Keep(scale);

    /// <summary>Wraca do dobierania rozdzielczości.</summary>
    /// <param name="relaxed">Czy wystarczy 30 klatek na sekundę.</param>
    public void FreeScale(bool relaxed)
    {
        resolution.Relaxed = relaxed;
        resolution.Release();
    }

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
            queryCount = TimersPerFrame * FrameCount,
        };
        ulong created;
        Check(vkCreateQueryPool(device, &info, null, &created));
        return created;
    }

    uint FirstTimer => TimersPerFrame * (uint)frameIndex;

    void StartTimer(nint commands)
    {
        vkCmdResetQueryPool(commands, timers, FirstTimer, TimersPerFrame);
        timersUsed = 1;
        // TopOfPipe złapałby koniec poprzedniej klatki, bo karta zaczyna
        // następną, zanim tamtą skończy.
        vkCmdWriteTimestamp(
            commands, PipelineStages.BottomOfPipe, timers, FirstTimer);
    }

    void EndStage(nint commands) => vkCmdWriteTimestamp(
        commands, PipelineStages.BottomOfPipe, timers,
        FirstTimer + timersUsed++);

    void StopTimer(nint commands)
    {
        EndStage(commands);
        CurrentFrame.Timed = true;
    }

    // Wołać, gdy karta skończyła już tę klatkę z poprzedniego obiegu.
    void ReadTimer()
    {
        if (!CurrentFrame.Timed) return;
        ulong* ticks = stackalloc ulong[(int)TimersPerFrame];
        Result result = vkGetQueryPoolResults(
            device, timers, FirstTimer, TimersPerFrame,
            TimersPerFrame * sizeof(ulong), ticks, sizeof(ulong),
            QueryResults.Bits64);
        // Nie każda karta umie mierzyć czas; wtedy skala się nie zmienia.
        int last = Stages.Length;
        if (result != Result.Success || ticks[last] <= ticks[0]) return;
        for (int i = 0; i < last; i++)
            stageTimes[i] =
                (long)(ticks[i + 1] - ticks[i]) * timerPeriod / 1e6f;
        resolution.Measure((ticks[last] - ticks[0]) * timerPeriod / 1e6f);
    }
}
