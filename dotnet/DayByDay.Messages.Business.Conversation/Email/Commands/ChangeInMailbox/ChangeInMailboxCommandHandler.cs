using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.Commands.ModifyEmail;
using DayByDay.Messages.Business.Conversation.Email.Commands.TrashEmail;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.ChangeInMailbox;

// The page of an email knows its ID here. Reading it here changes nothing in the mailbox, and this does.
internal sealed class ChangeInMailboxCommandHandler(MessageStore store, ISender sender)
    : IRequestHandler<ChangeInMailboxCommand, bool>
{
    public async Task<bool> Handle(ChangeInMailboxCommand command, CancellationToken ct)
    {
        var request = command.Request;
        await using var db = await store.Open(ct);
        var email = await db
            .Emails.Where(row => row.Id == command.MessageId)
            .Select(row => new { row.MailboxId, row.ExternalId })
            .SingleOrDefaultAsync(ct)
            ?? throw new ApiErrorException("message_missing", 404);
        if (email.ExternalId == null)
        {
            throw new ApiErrorException("email_missing", 404);
        }
        var flags = request is not { Read: null, Starred: null, Archived: null, Spam: null };
        if (!flags && request.Trashed == null)
        {
            throw ApiErrorException.Rejected("invalid_message", "read", "Send at least one change.");
        }
        if (flags)
        {
            await sender.Send(
                new ModifyEmailCommand(
                    new(
                        email.MailboxId,
                        [email.ExternalId],
                        Read: request.Read,
                        Starred: request.Starred,
                        Archived: request.Archived,
                        Spam: request.Spam
                    )
                ),
                ct
            );
        }
        return request.Trashed is not { } trashed
            || await sender.Send(new TrashEmailCommand(new(trashed, email.MailboxId, email.ExternalId)), ct);
    }
}
