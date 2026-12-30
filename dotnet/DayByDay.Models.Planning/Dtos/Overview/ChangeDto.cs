namespace DayByDay.Models.Planning.Dtos.Overview;

// Email changes carry metadata only: the subject as Title, and the sender and the mailbox in Meta.
public sealed record ChangeDto(
    string Type,
    string Id,
    string Kind,
    string Title,
    DateTimeOffset AtUtc,
    IReadOnlyDictionary<string, string?>? Meta = null
);
