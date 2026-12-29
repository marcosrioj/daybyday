using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.CheckSmsAttempt;

// Asks the provider about one attempt whose status, price or whole answer is missing.
internal sealed record CheckSmsAttemptCommand(Guid AttemptId) : IRequest<bool>;
