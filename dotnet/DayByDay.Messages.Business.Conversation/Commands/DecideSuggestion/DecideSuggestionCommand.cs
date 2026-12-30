using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.DecideSuggestion;

// Apply false dismisses the suggestion. Version is the one of the task or event that the user saw.
public sealed record DecideSuggestionCommand(Guid MessageId, bool Apply, string? Version) : IRequest<bool>;
