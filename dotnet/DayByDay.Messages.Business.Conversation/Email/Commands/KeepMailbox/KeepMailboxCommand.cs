using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.KeepMailbox;

internal sealed record KeepMailboxCommand(Guid AccountId, MailboxKeepRequestDto Request) : IRequest<bool>;
