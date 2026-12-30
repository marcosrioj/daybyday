using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Commands.DispatchEmail;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.SendEmailDraft;

// Sends a saved draft once. A draft that somebody changed in the mailbox after the approval is not the one that was approved,
// and one that is gone there may have been sent, so neither goes out.
internal sealed class SendEmailDraftCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    EmailAccounts accounts,
    EmailApprovals approvals,
    EmailOutbox outbox,
    EmailDrafts drafts,
    EmailHistory history,
    ISender sender,
    TimeProvider clock
) : IRequestHandler<SendEmailDraftCommand, MessageSendResultDto>
{
    public async Task<MessageSendResultDto> Handle(SendEmailDraftCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var once = EmailOutbox.Key(command.Approval, command.Id);
        if (await EmailOutbox.Sent(db, once, ct) is { } known)
        {
            // An approval that sent another email says nothing about this draft.
            return known == command.Id
                ? EmailOutbox.Confirmed(await outbox.Result(known, ct))
                : throw new ApiErrorException("message_approval_changed", 409);
        }
        var draft = (await drafts.Open(command.Id, ct)).Usable();
        var session = draft.Session;
        session.Use<IEmailSender>();
        EmailRules.RequireRecipient(draft.Letter.Headers.To);
        if (command.Approval != null)
        {
            approvals.Check(command.Approval, draft.Letter, session.Id, draft.Name);
        }
        var key = await store.Key(ct);
        ct.ThrowIfCancellationRequested();
        MessageEntry message;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockUser(ct);
            (message, _) = await EmailDrafts.Find(db, draft.Id, ct);
            if (message.Version != draft.Version)
            {
                throw ApiErrorException.Conflict;
            }
            await outbox.Send(
                db,
                key,
                await mailboxes.Row(db, mailboxes.Choose(session.Id), ct),
                draft.Letter,
                new(once, EmailOutbox.Use, "", clock.GetUtcNow() + EmailOutbox.Life),
                null,
                null,
                message,
                ct
            );
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        await sender.Send(new DispatchEmailCommand(message.Id), CancellationToken.None);
        var result = await outbox.Result(message.Id, CancellationToken.None);
        await history.Sent(
            "messages_send",
            await accounts.About(db, message.Id, CancellationToken.None),
            result,
            draft.Letter
        );
        return EmailOutbox.Confirmed(result);
    }
}
