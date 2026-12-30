using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.DispatchEmail;

// Sends one saved email that is due.
internal sealed record DispatchEmailCommand(Guid DispatchId) : IRequest<bool>;
