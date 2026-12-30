using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.TrashEmail;

internal sealed record TrashEmailCommand(EmailTrashRequestDto Request) : IRequest<bool>;
