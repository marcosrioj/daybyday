using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.DisconnectSmsPhone;

// Ends everything that the phone allowed: its consents and what waits to be sent, also to participants, because nobody
// would hear their answers. Conversations stay readable. False when no phone was connected.
internal sealed class DisconnectSmsPhoneCommandHandler(
    SmsStore store,
    MessageOrders orders,
    SmsConsents consents,
    MessageHistory history,
    TimeProvider clock
) : IRequestHandler<DisconnectSmsPhoneCommand, bool>
{
    public async Task<bool> Handle(DisconnectSmsPhoneCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        await db
            .Verifications.Where(row => row.State == VerificationEntry.Pending)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, VerificationEntry.Replaced)
                        .SetProperty(row => row.FinishedUtc, now),
                ct
            );
        // The phone of any mode, so that one from an earlier simulation can be removed as well.
        var phone = await db.Phones.SingleOrDefaultAsync(row => row.RevokedUtc == null, ct);
        if (phone == null)
        {
            await transaction.CommitAsync(ct);
            return false;
        }
        phone.RevokedUtc = now;
        phone.Version++;
        phone.UpdatedUtc = now;
        if (await store.Current(db, ct) is { } route)
        {
            await consents.End(db, route.Line, phone.Digest, ct);
        }
        await db.SaveChangesAsync(ct);
        await orders.Cancel(db, new(), MessageStates.Cancelled, "disconnected", ct);
        await transaction.CommitAsync(ct);
        await history.Record("sms_phone_disconnect", "Phone for text messages", "Connected", "Disconnected");
        return true;
    }
}
