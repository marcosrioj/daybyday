using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.DisconnectSmsPhone;

public sealed record DisconnectSmsPhoneCommand : IRequest<bool>;
