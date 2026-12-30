using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CreateEmailLabel;

internal sealed record CreateEmailLabelCommand(EmailLabelCreateRequestDto Request) : IRequest<string>;
