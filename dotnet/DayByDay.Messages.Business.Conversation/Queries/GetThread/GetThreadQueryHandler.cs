using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.GetThread;

// The newest messages of one conversation. Reading it does not mark it as read here, and changes nothing in a mailbox.
internal sealed class GetThreadQueryHandler(
    MessageStore store,
    MessageRights rights,
    MessageThreads threads,
    Mailboxes mailboxes,
    SmsComposer composer,
    MessageViews views
) : IRequestHandler<GetThreadQuery, MessageThreadDto>
{
    public async Task<MessageThreadDto> Handle(GetThreadQuery query, CancellationToken ct)
    {
        PageRules.Offset(query.Offset);
        await using var db = await store.Open(ct);
        var thread = await db.Conversations.AsNoTracking().SingleOrDefaultAsync(row => row.Id == query.Id, ct)
            ?? throw new ApiErrorException("message_thread_missing", 404);
        rights.Require(thread.Channel, MessageRights.Read);
        var key = await store.Key(ct);
        var email = thread.Channel == MessageChannels.Email;
        var most = email ? EmailLimits.MaxThreadMessages : MessageLimits.MaxMessages;
        var rows = await db
            .Messages.AsNoTracking()
            .Where(row => row.ConversationId == thread.Id)
            .OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.Id)
            .Skip(query.Offset)
            .Take(most + 1)
            .ToArrayAsync(ct);
        var page = rows.Take(most).Reverse().ToArray();
        return new(
            (await views.Threads(db, key, [thread], ct))[0],
            await views.Messages(db, key, page, ct),
            rows.Length > page.Length,
            await views.Number(db, key, thread, ct),
            email ? await Problem(db, thread, ct) : await Problem(db, key, thread, ct),
            thread.ExpiresUtc
        );
    }

    // Why the user cannot answer in it now, or null.
    private async Task<string?> Problem(MessagesDbContext db, ConversationEntry thread, CancellationToken ct)
    {
        if (thread.Kind != ConversationEntry.Guest)
        {
            return "own_conversation";
        }
        if (mailboxes.Find(thread.MailboxId!.Value) is not { } mailbox)
        {
            return CapabilityRules.Disconnected;
        }
        return !mailbox.Can<IEmailSender>() ? CapabilityRules.Unsupported
            : await db.Messages.AnyAsync(
                row => row.ConversationId == thread.Id && row.State != MessageStates.Draft,
                ct
            )
                ? null
            : "nothing_to_answer";
    }

    private async Task<string?> Problem(
        MessagesDbContext db,
        UserKey key,
        ConversationEntry thread,
        CancellationToken ct
    )
    {
        if (thread.Kind != ConversationEntry.Guest)
        {
            return "own_conversation";
        }
        if (thread.State != ConversationEntry.Open)
        {
            return "closed";
        }
        var item = await threads.About(db, thread, ct);
        if (item == null && thread.ItemKind != null)
        {
            return "item_removed";
        }
        var participant = await db.Participants.SingleOrDefaultAsync(
            row => row.Id == thread.ParticipantId && row.RemovedUtc == null,
            ct
        );
        return participant == null
            ? "participant_removed"
            : (await composer.Open(db, key, item, participant, thread, "", false, "", ct)).Problem;
    }
}
