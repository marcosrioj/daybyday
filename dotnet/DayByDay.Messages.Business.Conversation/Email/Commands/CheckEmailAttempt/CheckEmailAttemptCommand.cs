using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CheckEmailAttempt;

// Looks in the mailbox for an email that was sent, or whose answer was lost.
internal sealed record CheckEmailAttemptCommand(Guid AttemptId) : IRequest<bool>;
