using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.CheckSmsAttempt;

// Asks the provider about one attempt whose status, price or whole answer is missing.
internal sealed record CheckSmsAttemptCommand(Guid AttemptId) : IRequest<bool>;
