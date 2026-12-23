namespace DayByDay.Models.Knowledge.Constants;

public static class KnowledgeLimits
{
    // Up to 100 questions in one JSON body. One question fits in the 64 KiB of the host.
    public const int MaxBatchRequestBytes = 2 * 1024 * 1024;
}
