using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.BlockParticipant;

// From now on nothing that this person writes is kept, and nothing goes to them. Their conversations close and ask for
// nothing any more, but stay readable until their time to be deleted. The person learns nothing about it, and a mailbox still
// gets their email. An opt-out by text still counts.
internal sealed class BlockParticipantCommandHandler(
    MessageStore store,
    MessageRights rights,
    MessageOrders orders,
    MessageHistory history,
    TimeProvider clock
) : IRequestHandler<BlockParticipantCommand, bool>
{
    public async Task<bool> Handle(BlockParticipantCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var row = await db.Participants.SingleOrDefaultAsync(
            row => row.Id == command.Id && row.RemovedUtc == null,
            ct
        ) ?? throw new ApiErrorException("message_participant_missing", 404);
        rights.Require(row.Channel, MessageRights.Write);
        if (row.BlockedUtc != null == command.Blocked)
        {
            return true;
        }
        row.BlockedUtc = command.Blocked ? now : null;
        row.Version++;
        row.UpdatedUtc = now;
        await db.SaveChangesAsync(ct);
        if (command.Blocked)
        {
            await orders.Cancel(db, People.Orders(row), MessageStates.Cancelled, "person_blocked", ct);
            await db
                .Conversations.Where(item => item.ParticipantId == row.Id)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(item => item.State, ConversationEntry.Closed)
                            .SetProperty(item => item.Unread, 0)
                            .SetProperty(item => item.NeedsReview, false)
                            .SetProperty(item => item.Version, item => item.Version + 1),
                    ct
                );
            await db
                .Messages.Where(item => item.ParticipantId == row.Id && item.NeedsReview)
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.NeedsReview, false), ct);
            // What arrived a moment ago and was not read yet.
            await db
                .Receipts.Where(item =>
                    item.State == ReceiptEntry.Waiting && item.Sender == row.Digest && item.Control == null
                )
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(item => item.State, ReceiptEntry.Dropped)
                            .SetProperty(item => item.Outcome, "person_blocked")
                            .SetProperty(item => item.Payload, (byte[]?)null)
                            .SetProperty(item => item.NextAttemptUtc, (DateTimeOffset?)null)
                            .SetProperty(item => item.FinishedUtc, now),
                    ct
                );
        }
        await transaction.CommitAsync(ct);
        await history.Record(
            "messages_person_block",
            "Participant",
            command.Blocked ? "Not blocked" : "Blocked",
            command.Blocked ? "Blocked" : "Not blocked"
        );
        return true;
    }
}
