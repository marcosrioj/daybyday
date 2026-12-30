using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Commands.CreateEmailDraft;

// Saves a draft without sending it. One that answers a message joins its conversation.
internal sealed class CreateEmailDraftCommandHandler(
    MessageStore store,
    Mailboxes mailboxes,
    PlannerItems items,
    EmailAccounts accounts,
    EmailLetters letters,
    EmailOutbox outbox,
    EmailDrafts drafts,
    EmailHistory history
) : IRequestHandler<CreateEmailDraftCommand, MessageDraftResultDto>
{
    public async Task<MessageDraftResultDto> Handle(CreateEmailDraftCommand command, CancellationToken ct)
    {
        var request = command.Request;
        MailboxRules.Validate(request);
        var item = await items.Named(request.ItemKind, request.ItemId, ct);
        var origin =
            request.ReplyToId == null && request.ReplyToRemoteId == null
                ? null
                : new EmailLetters.Origin(request.ReplyToId, request.ReplyToRemoteId);
        var session =
            origin == null
                ? await mailboxes.Require(request.AccountId, ct)
                : await accounts.Of(origin, request.AccountId, ct);
        var parent = origin == null ? null : await letters.Parent(session, origin, ct);
        var letter = await letters.Draft(session, parent, request, ct);
        var key = await store.Key(ct);
        await using var db = await store.Open(ct);
        ct.ThrowIfCancellationRequested();
        MessageEntry message;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.LockUser(ct);
            if (
                await db.Messages.CountAsync(
                    row => row.State == MessageStates.Draft && row.Channel == MessageChannels.Email,
                    ct
                ) >= EmailLimits.MaxDrafts
            )
            {
                throw new ApiErrorException("message_draft_limit", 409);
            }
            message = await outbox.Draft(
                db,
                key,
                await mailboxes.Row(db, mailboxes.Choose(session.Id), ct),
                letter,
                item,
                null,
                null,
                null,
                ct
            );
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        await drafts.Mirror(message.Id, session, letter, CancellationToken.None);
        await history.Record("messages_draft_create", item, message.Id, EmailHistory.Outgoing(letter));
        return new(
            message.Id,
            message.ConversationId!.Value,
            null,
            message.Version,
            outbox.Preview(session, letter, $"{message.Id:N}:{message.Version}")
        );
    }
}
