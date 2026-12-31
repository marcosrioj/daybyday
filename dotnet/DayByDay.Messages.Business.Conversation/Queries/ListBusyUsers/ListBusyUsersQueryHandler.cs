using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.ListBusyUsers;

// Reads the due times of every user and nothing they own. Reminders by text are left alone while text messages are off.
internal sealed class ListBusyUsersQueryHandler(
    IDbContextFactory<MessagesDbContext> factory,
    SmsPolicy policy,
    TimeProvider clock
) : IRequestHandler<ListBusyUsersQuery, Guid[]>
{
    private const int Batch = 200;

    // A step that began longer ago than this was interrupted.
    private static readonly TimeSpan Interrupted = TimeSpan.FromMinutes(5);

    public async Task<Guid[]> Handle(ListBusyUsersQuery query, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var before = now - policy.Keep;
        await using var db = await factory.CreateDbContextAsync(ct);
        var due = Due(db, now, policy.Provider != null);
        return await (
            query.Old
                ? due.Union(Old(db, before))
                    .Union(MessageRetention.Expired(db, now).IgnoreQueryFilters().Select(row => row.UserId))
                : due
        )
            .OrderBy(user => user)
            .Take(Batch)
            .ToArrayAsync(ct);
    }

    private static IQueryable<Guid> Due(MessagesDbContext db, DateTimeOffset now, bool sms) =>
        db
            .Receipts.IgnoreQueryFilters()
            .Where(row => row.State == ReceiptEntry.Waiting && row.NextAttemptUtc <= now)
            .Select(row => row.UserId!.Value)
            .Union(
                db.Mailboxes.IgnoreQueryFilters().Where(row => row.CheckUtc <= now).Select(row => row.UserId)
            )
            .Union(
                db.Outcomes.IgnoreQueryFilters()
                    .Where(row =>
                        row.Stage == MessageStages.Sorting
                        && row.FinishedUtc == null
                        && row.StartedUtc < now - Interrupted
                    )
                    .Select(row => row.UserId)
            )
            .Union(
                db.Reminders.IgnoreQueryFilters()
                    .Where(row =>
                        row.State == ReminderEntry.Active
                        && row.CheckUtc <= now
                        && (sms || row.Channel != MessageChannels.Sms)
                    )
                    .Select(row => row.UserId)
            )
            .Union(
                db.Dispatches.IgnoreQueryFilters()
                    .Where(row =>
                        row.NotBeforeUtc <= now
                        && (
                            row.State == DispatchEntry.Queued
                            || (row.State == DispatchEntry.Claimed && row.ClaimedUntilUtc < now)
                        )
                    )
                    .Select(row => row.UserId)
            )
            .Union(
                db.Attempts.IgnoreQueryFilters()
                    .Where(row => row.NextCheckUtc <= now)
                    .Select(row => row.UserId)
            )
            .Union(
                db.Imports.IgnoreQueryFilters()
                    .Where(row => row.FinishedUtc == null && row.NextUtc <= now)
                    .Select(row => row.UserId)
            );

    // Users with something that was kept as long as it may be, also when nothing else of theirs is due any more.
    private static IQueryable<Guid> Old(MessagesDbContext db, DateTimeOffset before) =>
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
                    .Where(row => row.RemovedUtc < before && row.Address != "")
                    .Select(row => row.UserId)
            )
            .Union(
                db.Notifications.IgnoreQueryFilters()
                    .Where(row => row.CreatedUtc < before)
                    .Select(row => row.UserId)
            )
            .Union(
                db.Imports.IgnoreQueryFilters()
                    .Where(row => row.FinishedUtc < before)
                    .Select(row => row.UserId)
            )
            .Union(People.Idle(db, db.Participants.IgnoreQueryFilters(), before).Select(row => row.UserId));
}
