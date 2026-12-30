using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.FindRepeatedEvent;

// The ID of the event that a new email would repeat, or null. StartUtc is null for a whole day, and Link leads to the
// conversation at its provider when it has a page.
internal sealed record FindRepeatedEventQuery(
    string Title,
    DateOnly Day,
    DateTimeOffset? StartUtc,
    string Zone,
    string? Link
) : IRequest<string?>;
