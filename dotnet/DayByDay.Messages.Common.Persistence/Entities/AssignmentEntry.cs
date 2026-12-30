namespace DayByDay.Messages.Common.Persistence.Entities;

// The user who has a service number, for one generation of that number. At most one is open for a number and for a user.
public sealed class AssignmentEntry
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid LineId { get; init; }
    public int Generation { get; init; }
    public DateTimeOffset? SuspendedUtc { get; set; }
    public DateTimeOffset? EndedUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; init; }
}
