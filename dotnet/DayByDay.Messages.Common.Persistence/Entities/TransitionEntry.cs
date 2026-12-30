namespace DayByDay.Messages.Common.Persistence.Entities;

// A status of an attempt, kept once however often the provider reports it.
public sealed class TransitionEntry
{
    public const string Request = "request";
    public const string Callback = "callback";
    public const string Check = "check";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid AttemptId { get; init; }
    public required string Status { get; init; }
    public required string Source { get; init; }
    public int? ErrorCode { get; init; }
    public DateTimeOffset TimeUtc { get; init; }
}
