using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.ChangeInMailbox;

// A deliberate change of one saved email in its mailbox.
internal sealed record ChangeInMailboxCommand(Guid MessageId, MailboxChangeRequestDto Request)
    : IRequest<bool>;
