using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.DispatchSms;

// Decides about one message that waits and sends it when it may go now. False when another worker has it.
internal sealed record DispatchSmsCommand(Guid DispatchId) : IRequest<bool>;
