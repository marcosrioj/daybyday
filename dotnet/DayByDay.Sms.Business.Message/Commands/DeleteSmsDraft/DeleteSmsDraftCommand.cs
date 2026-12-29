using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.DeleteSmsDraft;

public sealed record DeleteSmsDraftCommand(Guid Id) : IRequest<bool>;
