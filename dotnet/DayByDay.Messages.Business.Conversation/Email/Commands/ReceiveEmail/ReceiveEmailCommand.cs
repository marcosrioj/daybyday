using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.ReceiveEmail;

internal sealed record ReceiveEmailCommand(EmailPushRequestDto Request, string? Authorization)
    : IRequest<bool>;
