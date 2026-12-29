using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Queries.ListSmsUsers;

// Reads the due times of every user and nothing they own. Reminders are left alone while text messages are off.
internal sealed class ListSmsUsersQueryHandler(
    IDbContextFactory<SmsDbContext> factory,
    SmsPolicy policy,
    TimeProvider clock
) : IRequestHandler<ListSmsUsersQuery, Guid[]>
{
    private const int Batch = 200;

    public async Task<Guid[]> Handle(ListSmsUsersQuery query, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var before = now - policy.Keep;
        var on = policy.Provider != null;
        await using var db = await factory.CreateDbContextAsync(ct);
        var receipts = db
            .Receipts.IgnoreQueryFilters()
            .Where(row => row.State == ReceiptEntry.Waiting && row.NextAttemptUtc <= now)
            .Select(row => row.UserId!.Value);
        var reminders = db
            .Reminders.IgnoreQueryFilters()
            .Where(row => on && row.State == ReminderEntry.Active && row.CheckUtc <= now)
            .Select(row => row.UserId);
        var orders = db
            .Dispatches.IgnoreQueryFilters()
            .Where(row =>
                row.NotBeforeUtc <= now
                && (
                    row.State == DispatchEntry.Queued
                    || (row.State == DispatchEntry.Claimed && row.ClaimedUntilUtc < now)
                )
            )
            .Select(row => row.UserId);
        var attempts = db
            .Attempts.IgnoreQueryFilters()
            .Where(row => row.NextCheckUtc <= now)
            .Select(row => row.UserId);
        var due = receipts.Union(reminders).Union(orders).Union(attempts);
        return await (query.Old ? due.Union(Old(db, before)) : due)
            .OrderBy(user => user)
            .Take(Batch)
            .ToArrayAsync(ct);
    }

    // Users with something that was kept as long as it may be, also when nothing else of theirs is due any more.
    private static IQueryable<Guid> Old(SmsDbContext db, DateTimeOffset before) =>
        db
            .Conversations.IgnoreQueryFilters()
            .Where(row => row.UpdatedUtc < before)
            .Select(row => row.UserId)
            .Union(
                db.Messages.IgnoreQueryFilters()
                    .Where(row => row.ConversationId == null && row.UpdatedUtc < before)
                    .Select(row => row.UserId)
            )
            .Union(
                db.Receipts.IgnoreQueryFilters()
                    .Where(row => row.UserId != null && row.CreatedUtc < before && row.FinishedUtc != null)
                    .Select(row => row.UserId!.Value)
            )
            .Union(
                db.Verifications.IgnoreQueryFilters()
                    .Where(row => row.CreatedUtc < before)
                    .Select(row => row.UserId)
            )
            .Union(
                db.Phones.IgnoreQueryFilters().Where(row => row.RevokedUtc < before).Select(row => row.UserId)
            )
            .Union(
                db.Participants.IgnoreQueryFilters()
                    .Where(row => row.RemovedUtc < before && row.Number != "")
                    .Select(row => row.UserId)
            )
            .Union(
                SmsPeople.Idle(db, db.Participants.IgnoreQueryFilters(), before).Select(row => row.UserId)
            );
}
