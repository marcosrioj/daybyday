using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.ChangeThread;

// Read and reviewed are marks of the owner in DayByDay. They change nothing in a mailbox, and say nothing about whether a
// participant read a message, which nobody can know. Closing a conversation ends what waits in it. A text conversation cannot
// be opened again, because the next message begins another one. One of a mailbox goes on in the same thread.
internal sealed class ChangeThreadCommandHandler(
    MessageStore store,
    MessageRights rights,
    MessageOrders orders,
    TimeProvider clock
) : IRequestHandler<ChangeThreadCommand, bool>
{
    public async Task<bool> Handle(ChangeThreadCommand command, CancellationToken ct)
    {
        var request = command.Request;
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var thread = await db.Conversations.SingleOrDefaultAsync(row => row.Id == command.Id, ct)
            ?? throw new ApiErrorException("message_thread_missing", 404);
        rights.Require(thread.Channel, MessageRights.Write);
        if (request.Closed == false && thread.State == ConversationEntry.Closed)
        {
            if (thread.Channel == MessageChannels.Sms)
            {
                throw ApiErrorException.Rejected(
                    "invalid_message",
                    "closed",
                    "A closed conversation stays closed."
                );
            }
            thread.State = ConversationEntry.Open;
        }
        if (request.Read == true)
        {
            thread.Unread = 0;
        }
        if (request.Reviewed == true)
        {
            thread.NeedsReview = false;
            await db
                .Messages.Where(row => row.ConversationId == thread.Id && row.NeedsReview)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.NeedsReview, false), ct);
        }
        if (request.Closed == true && thread.State == ConversationEntry.Open)
        {
            thread.State = ConversationEntry.Closed;
            thread.UpdatedUtc = clock.GetUtcNow();
            await orders.Cancel(db, new(Conversation: thread.Id), MessageStates.Cancelled, "closed", ct);
        }
        thread.Version++;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
