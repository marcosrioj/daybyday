namespace DayByDay.Models.Planning.Dtos.Planner;

// What another feature shows of a task, an event or one date of a repeating event. Kind is task or event. Date is the due
// date of a task or the first day of an all-day event.
public sealed record RecordSummaryDto(
    string Kind,
    string Id,
    string Title,
    DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc,
    DateOnly? Date
);
