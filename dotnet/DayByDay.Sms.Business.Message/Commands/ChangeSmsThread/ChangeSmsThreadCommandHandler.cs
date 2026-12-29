using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.ChangeSmsThread;

// Read and reviewed are marks of the owner in DayByDay. They say nothing about whether a participant read a message, which
// nobody can know. Closing a conversation ends its codes and what waits in it, and it cannot be opened again.
internal sealed class ChangeSmsThreadCommandHandler(SmsStore store, SmsRoutes routes, TimeProvider clock)
    : IRequestHandler<ChangeSmsThreadCommand, bool>
{
    public async Task<bool> Handle(ChangeSmsThreadCommand command, CancellationToken ct)
    {
        var request = command.Request;
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var thread = await db.Conversations.SingleOrDefaultAsync(row => row.Id == command.Id, ct)
            ?? throw new ApiErrorException("sms_conversation_missing", 404);
        if (request.Closed == false && thread.State == ConversationEntry.Closed)
        {
            throw ApiErrorException.Rejected("invalid_sms", "closed", "A closed conversation stays closed.");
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
            await routes.End(db, new(Conversation: thread.Id), SmsStates.Cancelled, "closed", ct);
        }
        thread.Version++;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
