namespace DayByDay.Models.Memory.Constants;

public static class MemoryLimits
{
    // Up to 100 questions in one JSON body. One question fits in the 64 KiB of the host.
    public const int MaxBatchRequestBytes = 2 * 1024 * 1024;
}
