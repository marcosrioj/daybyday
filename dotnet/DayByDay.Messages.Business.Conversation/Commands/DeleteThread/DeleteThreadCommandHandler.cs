using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Recording;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Erasure;
using DayByDay.Models.Messages.Constants;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.DeleteThread;

// Only the copy here goes. The next message of the thread begins it anew. A text conversation has no other copy, and its
// messages prove what was sent, so it stays for its time.
internal sealed class DeleteThreadCommandHandler(
    MessageStore store,
    MessageRights rights,
    MessageOrders orders,
    EmailParcels parcels,
    EmailHistory history
) : IRequestHandler<DeleteThreadCommand, bool>
{
    public async Task<bool> Handle(DeleteThreadCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var thread = await db
            .Conversations.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == command.Id, ct)
            ?? throw new ApiErrorException("message_thread_missing", 404);
        rights.Require(thread.Channel, MessageRights.Write);
        if (thread.Channel != MessageChannels.Email)
        {
            throw ChannelRules.Unsupported(
                "threadId",
                "A text conversation goes by itself when its time is over."
            );
        }
        await orders.Cancel(db, new(Conversation: thread.Id), MessageStates.Cancelled, "deleted", ct);
        if (await db.Sends(row => row.ConversationId == thread.Id, ct))
        {
            throw new ApiErrorException("message_sending", 409);
        }
        var messages = await db
            .Messages.Where(row => row.ConversationId == thread.Id)
            .Select(row => row.Id)
            .ToArrayAsync(ct);
        var files = await MessageRows.Delete(db, messages, ct);
        await db.Conversations.Where(row => row.Id == thread.Id).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        foreach (var file in files)
        {
            await parcels.Forget(file);
        }
        await history.Record(
            "messages_thread_delete",
            EmailHistory.Target,
            [new("Saved copy of a conversation", $"{messages.Length} messages", "Deleted")]
        );
        return true;
    }
}
