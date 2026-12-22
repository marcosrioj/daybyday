namespace DayByDay.Security.Common.Persistence.Entities;

public sealed class ActivityEntry
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid? InteractionId { get; set; }
    public required string Source { get; set; }

    // The assistant's name when it made the change. It is a copy, so it stays after the assistant is disconnected.
    public string? Agent { get; set; }
    public required string Action { get; set; }
    public required string Status { get; set; }
    public required string Target { get; set; }
    public required string Detail { get; set; }
    public required string Outcome { get; set; }
    public string? ChangesJson { get; set; }
    public DateTimeOffset StartedUtc { get; set; }
    public DateTimeOffset? FinishedUtc { get; set; }
}
