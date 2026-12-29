using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.DisconnectSmsPhone;

public sealed record DisconnectSmsPhoneCommand : IRequest<bool>;
