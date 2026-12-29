using DayByDay.Models.Sms.Constants;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Persistence;

// Ends what was planned for a phone, a conversation or a user: the messages that still wait and the codes that still work.
// What a provider already took cannot be taken back. The caller owns the transaction and scopes the context.
internal sealed class SmsRoutes(SmsPolicy policy, TimeProvider clock)
{
    // What to end. Every filter that is left out covers everything of the user.
    public sealed record Scope(
        string? Recipient = null,
        Guid? Conversation = null,
        Guid? Assignment = null,
        string? Kind = null
    );

    // Ends the waiting messages with this state and reason.
    public async Task Cancel(SmsDbContext db, Scope scope, string state, string reason, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var ids = await db
            .Dispatches.Where(row =>
                (row.State == DispatchEntry.Queued || row.State == DispatchEntry.Claimed)
                && row.Use != SmsPolicy.Control
                && (scope.Recipient == null || row.Destination == scope.Recipient)
                && (scope.Assignment == null || row.AssignmentId == scope.Assignment)
            )
            .Join(
                db.Messages.Where(item =>
                    (scope.Conversation == null || item.ConversationId == scope.Conversation)
                    && (scope.Kind == null || item.Kind == scope.Kind)
                ),
                row => row.Id,
                item => item.Id,
                (row, item) => row.Id
            )
            .ToArrayAsync(ct);
        foreach (var part in ids.Chunk(500))
        {
            // A worker that already saved an attempt moved the row on, and then its result decides.
            await db
                .Dispatches.Where(row =>
                    part.Contains(row.Id)
                    && (row.State == DispatchEntry.Queued || row.State == DispatchEntry.Claimed)
                )
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, DispatchEntry.Done), ct);
            await db
                .Messages.Where(row =>
                    part.Contains(row.Id)
                    && row.State == SmsStates.Pending
                    && db.Dispatches.Any(order => order.Id == row.Id && order.State == DispatchEntry.Done)
                )
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.State, state)
                            .SetProperty(row => row.Reason, reason)
                            .SetProperty(row => row.UpdatedUtc, now),
                    ct
                );
        }
    }

    // Ends the codes that nobody used yet.
    public Task Revoke(SmsDbContext db, Scope scope, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db
            .Codes.Where(row =>
                row.UsedUtc == null
                && row.RevokedUtc == null
                && (scope.Recipient == null || row.Sender == scope.Recipient)
                && (scope.Assignment == null || row.AssignmentId == scope.Assignment)
                && (scope.Conversation == null || row.ConversationId == scope.Conversation)
            )
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.RevokedUtc, now), ct);
    }

    public async Task End(SmsDbContext db, Scope scope, string state, string reason, CancellationToken ct)
    {
        await Cancel(db, scope, state, reason, ct);
        await Revoke(db, scope, ct);
    }

    // Takes a number from its user. The next user gets another generation, and nobody gets it before the quarantine ends.
    // The caller holds the lock of the messaging service.
    public async Task Release(SmsDbContext db, AssignmentEntry assignment, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await End(db, new(Assignment: assignment.Id), SmsStates.Cancelled, "number_changed", ct);
        await db
            .Conversations.Where(row =>
                row.AssignmentId == assignment.Id && row.State == ConversationEntry.Open
            )
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, ConversationEntry.Closed)
                        .SetProperty(row => row.Version, row => row.Version + 1)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
        await db
            .Assignments.Where(row => row.Id == assignment.Id && row.EndedUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.EndedUtc, now), ct);
        var until = now + policy.Quarantine;
        await db
            .Lines.Where(row => row.Id == assignment.LineId && row.Generation == assignment.Generation)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Generation, row => row.Generation + 1)
                        .SetProperty(row => row.QuarantineUntilUtc, until)
                        .SetProperty(row => row.Version, row => row.Version + 1)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
    }
}
