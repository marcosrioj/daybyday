using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.DeleteMailLabel;

internal sealed record DeleteMailLabelCommand(string Id) : IRequest<bool>;
