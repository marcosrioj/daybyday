using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.FindRepeatedTask;

// The ID of the task that a new email would repeat, or null.
internal sealed record FindRepeatedTaskQuery(
    string Title,
    DateOnly? Date,
    DateOnly Today,
    string From,
    string ThreadId,
    string? Link
) : IRequest<string?>;
