namespace DayByDay.Models.Planning.Dtos.Overview;

// Mail changes carry metadata only: the subject as Title and the sender in Meta.
public sealed record ChangeDto(
    string Type,
    string Id,
    string Kind,
    string Title,
    DateTimeOffset AtUtc,
    IReadOnlyDictionary<string, string?>? Meta = null
);
