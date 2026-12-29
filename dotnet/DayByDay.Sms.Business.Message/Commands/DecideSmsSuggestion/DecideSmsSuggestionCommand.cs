using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.DecideSmsSuggestion;

// Apply false dismisses the suggestion. Version is the one of the task or event that the user saw.
public sealed record DecideSmsSuggestionCommand(Guid MessageId, bool Apply, string? Version) : IRequest<bool>;
