using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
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

namespace DayByDay.Messages.Business.Conversation.Email.Commands.UpdateEmailDraft;

// Replaces the recipients, the text and the files of a draft. An approval of the earlier one no longer counts.
internal sealed class UpdateEmailDraftCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    EmailAccounts accounts,
    EmailLetters letters,
    EmailFiles files,
    EmailOutbox outbox,
    EmailDrafts drafts,
    EmailHistory history
) : IRequestHandler<UpdateEmailDraftCommand, MessageDraftResultDto>
{
    public async Task<MessageDraftResultDto> Handle(UpdateEmailDraftCommand command, CancellationToken ct)
    {
        var request = command.Request;
        MailboxRules.Validate(request);
        var draft = (await drafts.Open(command.Id, ct)).Usable();
        if (draft.Version != request.Version)
        {
            throw ApiErrorException.Conflict;
        }
        var held =
            request.Attachments == null
                ? await EmailDrafts.Files(draft, files.Current, ct)
                : draft.Letter.Files;
        var letter = await letters.Change(
            draft.Session,
            draft.Letter with
            {
                Files = held,
                Held = [],
            },
            request,
            ct
        );
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        ct.ThrowIfCancellationRequested();
        var saved = await EmailDrafts.Change(draft, letter, CancellationToken.None);
        ct = CancellationToken.None;
        MessageEntry message;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockUser(ct);
            (message, var row) = await EmailDrafts.Find(db, draft.Id, ct);
            if (message.Version != request.Version)
            {
                throw ApiErrorException.Conflict;
            }
            await outbox.Draft(
                db,
                key,
                await mailboxes.Row(db, mailboxes.Choose(draft.Session.Id), ct),
                letter,
                null,
                null,
                message,
                null,
                ct
            );
            if (saved != null)
            {
                EmailDrafts.Take(row, saved);
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        if (saved == null)
        {
            await drafts.Mirror(message.Id, draft.Session, letter, ct);
        }
        await history.Record(
            "messages_draft_update",
            await accounts.About(db, message.Id, CancellationToken.None),
            message.Id,
            EmailHistory.Compare(draft.Letter, letter)
        );
        return new(
            message.Id,
            message.ConversationId!.Value,
            null,
            message.Version,
            outbox.Preview(draft.Session, letter, $"{message.Id:N}:{message.Version}")
        );
    }
}
