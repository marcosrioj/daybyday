using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.ModifyEmail;

internal sealed record ModifyEmailCommand(EmailModifyRequestDto Request) : IRequest<bool>;
