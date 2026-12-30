using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.RecordSmsReport;

// Reports come twice, late and before the answer to the request. Each status is kept once, the state never goes back, and
// two different ends are looked up at the provider. False when the report is not about this attempt.
internal sealed class RecordSmsReportCommandHandler(SmsStore store, SmsLedger ledger, TimeProvider clock)
    : IRequestHandler<RecordSmsReportCommand, bool>
{
    public async Task<bool> Handle(RecordSmsReportCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var report = command.Report;
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockAttempt(command.AttemptId, ct);
        var attempt = await db.Attempts.SingleOrDefaultAsync(row => row.Id == command.AttemptId, ct);
        // A second message ID for the same attempt would mean a second message. It never replaces the first.
        if (attempt == null || (attempt.ExternalId != null && attempt.ExternalId != report.MessageId))
        {
            return false;
        }
        var order = await db.Dispatches.SingleAsync(row => row.Id == attempt.DispatchId, ct);
        var message = await db.Messages.SingleAsync(row => row.Id == attempt.DispatchId, ct);
        var known = attempt.ExternalId != null;
        attempt.ExternalId = report.MessageId;
        await Transition(db, attempt, command, now, ct);

        var (next, conflict) = StatusRules.Merge(
            attempt.Status,
            report.Status,
            command.Source == TransitionEntry.Check
        );
        if (next == report.Status)
        {
            attempt.ErrorCode = report.ErrorCode;
        }
        attempt.Status = next;
        attempt.Conflicted |= conflict;
        attempt.UpdatedUtc = now;
        order.State = DispatchEntry.Done;

        message.State = StatusRules.Message(next);
        message.Reason = StatusRules.Reason(attempt.ErrorCode);
        message.AcceptedUtc ??= now;
        message.DeliveredUtc =
            message.State == MessageStates.Delivered ? message.DeliveredUtc ?? now : message.DeliveredUtc;
        message.Segments = report.Segments ?? message.Segments;
        message.UpdatedUtc = now;
        var line = await Line(db, order.AssignmentId, ct);
        var paid = Settle(attempt, message, report);
        Schedule(attempt, command.Source, conflict, now);
        await db.SaveChangesAsync(ct);

        if (!known)
        {
            await Contacted(db, line, order, message, now, ct);
        }
        if (message.State == MessageStates.Failed)
        {
            await Review(db, message, ct);
        }
        if (attempt.ErrorCode == 21610)
        {
            await SmsOptOuts.Refused(db, order.Provider, line.ServiceSid, order.Destination, now, ct);
        }
        if (command.Source == TransitionEntry.Callback)
        {
            await db
                .Lines.Where(row => row.Id == line.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.LastStatusUtc, now), ct);
        }
        await transaction.CommitAsync(ct);
        if (paid is { } price)
        {
            await ledger.Settle(
                DateOnly.FromDateTime(attempt.CreatedUtc.UtcDateTime),
                attempt.Provider,
                UsageEntry.Outbound,
                message.Currency,
                attempt.OutboundMicros,
                price,
                ct
            );
        }
        return true;
    }

    private static async Task Transition(
        MessagesDbContext db,
        AttemptEntry attempt,
        RecordSmsReportCommand command,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var status = command.Report.Status;
        if (
            !StatusRules.IsKnown(status)
            || await db.Transitions.AnyAsync(row => row.AttemptId == attempt.Id && row.Status == status, ct)
        )
        {
            return;
        }
        db.Transitions.Add(
            new()
            {
                Id = Guid.NewGuid(),
                UserId = attempt.UserId,
                AttemptId = attempt.Id,
                Status = status,
                Source = command.Source,
                ErrorCode = command.Report.ErrorCode,
                TimeUtc = now,
            }
        );
    }

    // The provider's price replaces the estimate once. A price in another currency than the settings expect is not mixed
    // into the budget, and then the estimate stays.
    private static long? Settle(AttemptEntry attempt, MessageEntry message, SmsReport report)
    {
        if (attempt.Settled || report.PriceMicros is not { } price)
        {
            return null;
        }
        attempt.Settled = true;
        if (report.Currency != message.Currency)
        {
            return null;
        }
        message.PriceMicros = price;
        return price;
    }

    // Callbacks bring the statuses. A look finds one that got lost, and the price, which comes later.
    private static void Schedule(AttemptEntry attempt, string source, bool conflict, DateTimeOffset now)
    {
        if (StatusRules.IsFinal(attempt.Status) && attempt.Settled && !conflict)
        {
            attempt.NextCheckUtc = null;
        }
        else if (conflict)
        {
            attempt.NextCheckUtc = now;
        }
        else if (source == TransitionEntry.Request)
        {
            attempt.NextCheckUtc = now + RetryRules.NextCheck(0, attempt.Provider == LineEntry.Simulated);
        }
    }

    private static Task<LineEntry> Line(MessagesDbContext db, Guid? assignment, CancellationToken ct) =>
        db
            .Assignments.Where(row => row.Id == assignment)
            .Join(db.Lines, row => row.LineId, line => line.Id, (row, line) => line)
            .AsNoTracking()
            .SingleAsync(ct);

    // The provider has the first message to this phone, so the person was told who writes and how to stop.
    private static async Task Contacted(
        MessagesDbContext db,
        LineEntry line,
        DispatchEntry order,
        MessageEntry message,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var generation = await db
            .Assignments.Where(row => row.Id == order.AssignmentId)
            .Select(row => row.Generation)
            .SingleAsync(ct);
        await db.LockService(line.ServiceSid, ct);
        if (
            !await db.Contacts.AnyAsync(
                row =>
                    row.LineId == line.Id
                    && row.Generation == generation
                    && row.Recipient == order.Destination,
                ct
            )
        )
        {
            db.Contacts.Add(
                new()
                {
                    LineId = line.Id,
                    Generation = generation,
                    Recipient = order.Destination,
                    CreatedUtc = now,
                }
            );
            await db.SaveChangesAsync(ct);
        }
        if (message.Leg == MessageEntry.Participant && message.ConversationId != null)
        {
            await db
                .Conversations.Where(row => row.Id == message.ConversationId && row.IntroducedUtc == null)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.IntroducedUtc, now), ct);
        }
    }

    // The owner sees that a participant did not get the message.
    private static async Task Review(MessagesDbContext db, MessageEntry message, CancellationToken ct)
    {
        if (message.Leg != MessageEntry.Participant || message.ConversationId == null)
        {
            return;
        }
        await db
            .Conversations.Where(row => row.Id == message.ConversationId && !row.NeedsReview)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.NeedsReview, true), ct);
    }
}
