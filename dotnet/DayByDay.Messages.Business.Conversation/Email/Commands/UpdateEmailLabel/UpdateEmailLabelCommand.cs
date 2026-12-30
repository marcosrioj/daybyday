using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.UpdateEmailLabel;

internal sealed record UpdateEmailLabelCommand(string Id, EmailLabelUpdateRequestDto Request)
    : IRequest<bool>;
