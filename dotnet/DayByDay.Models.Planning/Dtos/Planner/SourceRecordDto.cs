namespace DayByDay.Models.Planning.Dtos.Planner;

// A task or an event with the message or entry that it came from, by its ID at the provider. Kind is task or event.
public sealed record SourceRecordDto(string ExternalId, string Kind, string Id);
