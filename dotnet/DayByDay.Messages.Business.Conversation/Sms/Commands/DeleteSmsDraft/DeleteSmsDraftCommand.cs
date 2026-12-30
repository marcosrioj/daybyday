using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.DeleteSmsDraft;

internal sealed record DeleteSmsDraftCommand(Guid Id) : IRequest<bool>;
