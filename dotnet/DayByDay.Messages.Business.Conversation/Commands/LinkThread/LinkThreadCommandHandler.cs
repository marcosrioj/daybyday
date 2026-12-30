using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.LinkThread;

// Puts a task or event next to a conversation, or takes it away. Nothing is sent, and an approval that the user already has
// stays good: the messages, a confirmation and the time that the person was told are about the first one. A text
// conversation keeps the one with which it began. An email conversation begins about none, so its first link is that one
// until the user takes it away. A closed conversation can be linked too, because it stays readable.
internal sealed class LinkThreadCommandHandler(
    MessageStore store,
    MessageRights rights,
    PlannerItems items,
    MessageThreads threads,
    MessageHistory history
) : IRequestHandler<LinkThreadCommand, bool>
{
    public async Task<bool> Handle(LinkThreadCommand command, CancellationToken ct)
    {
        // A link to something that was deleted can still be taken away.
        var item = await items.Find(command.ItemKind, command.ItemId, ct);
        if (command.Linked && item == null)
        {
            throw new ApiErrorException("message_record_missing", 404);
        }
        if (command.Linked && item!.Series)
        {
            throw new ApiErrorException("message_occurrence_required", 409);
        }
        var id = item?.Id ?? command.ItemId;
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var thread = await db.Conversations.SingleOrDefaultAsync(row => row.Id == command.ThreadId, ct)
            ?? throw new ApiErrorException("message_thread_missing", 404);
        rights.Require(thread.Channel, MessageRights.Write);
        // The reminders of one item are about that item only. The user's own notes are about anything.
        if (thread is { Kind: ConversationEntry.Personal, ItemKind: not null })
        {
            throw new ApiErrorException("message_own_thread", 409);
        }
        var first = thread.ItemKind == command.ItemKind && thread.ItemId == id;
        if (first && !command.Linked && thread.Channel == MessageChannels.Sms)
        {
            throw new ApiErrorException("message_first_record", 409);
        }
        var linked =
            first
            || await db.Links.AnyAsync(
                row =>
                    row.ConversationId == thread.Id && row.ItemKind == command.ItemKind && row.ItemId == id,
                ct
            );
        if (linked == command.Linked)
        {
            return true;
        }
        if (!command.Linked)
        {
            await threads.Detach(db, thread, command.ItemKind, id, ct);
        }
        else if ((await items.Linked(db, [thread.Id], ct))[thread.Id].Count() >= MessageLimits.MaxLinks)
        {
            throw new ApiErrorException("message_link_limit", 409);
        }
        else
        {
            await threads.Attach(db, thread, item!, ct);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (item != null)
        {
            await history.Record(
                "messages_link",
                item,
                "Conversation",
                command.Linked ? "Not linked" : "Linked",
                command.Linked ? "Linked" : "Not linked"
            );
        }
        return true;
    }
}
