using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.StartMailboxImport;

// Copies the earlier mail of a mailbox. The worker does it page by page, and the ID names the import.
internal sealed record StartMailboxImportCommand(Guid AccountId, MailboxImportRequestDto Request)
    : IRequest<Guid>;
