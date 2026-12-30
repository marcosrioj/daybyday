namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// When to try again. Only a request that the provider certainly did not take is sent again. Everything else is looked up.
internal static class RetryRules
{
    // How often one message is offered to the provider.
    public const int MaxAttempts = 5;

    // How long a worker may decide about a message before another one takes it.
    public static readonly TimeSpan Claim = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan[] Sends =
    [
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(8),
        TimeSpan.FromMinutes(30),
    ];

    // A status usually arrives by itself. These find the ones that did not, and the price, which comes later.
    private static readonly TimeSpan[] Checks =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(4),
        TimeSpan.FromHours(12),
        TimeSpan.FromHours(24),
        TimeSpan.FromHours(24),
    ];

    private static readonly TimeSpan[] Receipts =
    [
        TimeSpan.FromSeconds(10),
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
    ];

    // Attempts is how many were made. Null when there is no further one.
    public static TimeSpan? AfterRefusal(int attempts) =>
        attempts >= 1 && attempts < MaxAttempts ? Sends[attempts - 1] : null;

    // Null after the last look, about three days after the message. A simulated message has its whole life in seconds and no
    // callback, so the looks follow each other.
    public static TimeSpan? NextCheck(int checks, bool simulated) =>
        simulated ? (checks < 6 ? TimeSpan.FromSeconds(4) : null)
        : checks < Checks.Length ? Checks[checks]
        : null;

    // A message that arrived is never given up. The last interval repeats.
    public static TimeSpan AfterFailure(int attempts) => Receipts[Math.Min(attempts, Receipts.Length - 1)];
}
