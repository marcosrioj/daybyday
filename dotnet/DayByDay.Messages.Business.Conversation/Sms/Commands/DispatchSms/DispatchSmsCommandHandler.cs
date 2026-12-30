using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.Commands.RecordSmsReport;
using DayByDay.Messages.Business.Conversation.Sms.Compose;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.DispatchSms;

// One message goes to the provider at most once at a time and, after an uncertain answer, never again:
// 1. A worker claims the order, so two workers never decide about the same one.
// 2. Everything that allows the message is read again, under the locks of the opt-outs and of the budget.
// 3. The attempt and its cost are saved, and only then the provider is asked.
// 4. The answer is saved. A lost answer leaves the attempt, which a check looks up at the provider.
internal sealed class DispatchSmsCommandHandler(
    SmsStore store,
    SmsPolicy policy,
    SmsProviders providers,
    PlannerItems items,
    MessageThreads threads,
    SmsLedger ledger,
    IUserDirectory users,
    ILookupDigest digest,
    ISender sender,
    ILogger<DispatchSmsCommandHandler> logger,
    TimeProvider clock
) : IRequestHandler<DispatchSmsCommand, bool>
{
    // How long an exchange lasts in which an answer may also go out in the evening.
    private static readonly TimeSpan Exchange = TimeSpan.FromHours(1);

    // A database that missed the replies of a day may not know who opted out.
    private static readonly TimeSpan MaxGap = TimeSpan.FromHours(24);

    private sealed record Ready(OutboundSms Message, AttemptEntry Attempt, string ServiceSid);

    public async Task<bool> Handle(DispatchSmsCommand command, CancellationToken ct)
    {
        var claim = Guid.NewGuid();
        await using var db = await store.Open(ct);
        if (!await Claim(db, command.DispatchId, claim, ct))
        {
            return false;
        }
        if (await Prepare(db, command.DispatchId, claim, ct) is not { } ready)
        {
            return true;
        }
        SendResult result;
        try
        {
            result = await providers.Current!.Send(ready.Message);
        }
        catch (Exception error)
        {
            // Nothing says how far the request came, so it counts as sent until a check finds out.
            logger.LogWarning("A text message ended without an answer ({Reason}).", error.GetType().Name);
            result = new SendResult.Uncertain();
        }
        // The provider may have the message now. A shutdown or a restore must not lose what it said.
        switch (result)
        {
            case SendResult.Accepted accepted:
                await sender.Send(
                    new RecordSmsReportCommand(ready.Attempt.Id, accepted.Report, TransitionEntry.Request),
                    CancellationToken.None
                );
                break;
            case SendResult.Refused refused:
                await Refuse(db, command.DispatchId, ready, refused, CancellationToken.None);
                break;
            default:
                var now = clock.GetUtcNow();
                await MessageAttempts.Lose(
                    db,
                    ready.Attempt.Id,
                    command.DispatchId,
                    now + RetryRules.NextCheck(0, policy.Simulated),
                    now,
                    CancellationToken.None
                );
                break;
        }
        return true;
    }

    private async Task<bool> Claim(MessagesDbContext db, Guid id, Guid claim, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await db
                .Dispatches.Where(row =>
                    row.Id == id
                    && row.NotBeforeUtc <= now
                    && (
                        row.State == DispatchEntry.Queued
                        || (row.State == DispatchEntry.Claimed && row.ClaimedUntilUtc < now)
                    )
                )
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.State, DispatchEntry.Claimed)
                            .SetProperty(row => row.ClaimId, claim)
                            .SetProperty(row => row.ClaimedUntilUtc, now + RetryRules.Claim),
                    ct
                ) == 1;
    }

    // The message and its saved attempt when it may go now, else null with the order ended or put back.
    private async Task<Ready?> Prepare(MessagesDbContext db, Guid id, Guid claim, CancellationToken ct)
    {
        var key = await store.Key(ct);
        var order = await db.Dispatches.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        var message = await db.Messages.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        var assignment = await db
            .Assignments.AsNoTracking()
            .SingleAsync(row => row.Id == order.AssignmentId, ct);
        var service = await db
            .Lines.Where(row => row.Id == assignment.LineId)
            .Select(row => row.ServiceSid)
            .SingleAsync(ct);
        var number = key.OpenRecipient(order.Id, order.Recipient);
        var profile = await users.Find(order.UserId, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockService(service, ct);
        await db.LockSpending(ct);
        var now = clock.GetUtcNow();
        var line = await db.Lines.AsNoTracking().SingleAsync(row => row.Id == assignment.LineId, ct);
        var facts = await Read(db, order, message, line, number, profile != null, now, ct);
        var verdict = DispatchRules.Decide(facts);
        var mine = db.Dispatches.Where(row =>
            row.Id == id && row.State == DispatchEntry.Claimed && row.ClaimId == claim
        );
        if (!verdict.Send)
        {
            await Postpone(db, mine, message, verdict, now, ct);
            await transaction.CommitAsync(ct);
            return null;
        }
        // Cancelled a moment ago when this changes no row.
        if (
            await mine.ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, DispatchEntry.Sending)
                        .SetProperty(row => row.Attempts, row => row.Attempts + 1),
                ct
            ) == 0
        )
        {
            return null;
        }
        var parts = SmsLedger.Parts(message.Segments, policy.Prices);
        var attempt = new AttemptEntry
        {
            Id = Guid.NewGuid(),
            UserId = order.UserId,
            DispatchId = id,
            Reference = SmsOutbox.Reference(),
            Provider = order.Provider,
            Account = providers.Current!.Account ?? "",
            Status = AttemptEntry.Created,
            OutboundMicros = parts.Outbound,
            CarrierMicros = parts.Carrier,
            NextCheckUtc = now + RetryRules.Claim,
            CreatedUtc = now,
            UpdatedUtc = now,
        };
        db.Attempts.Add(attempt);
        await db.SaveChangesAsync(ct);
        if (order.Attempts == 0)
        {
            await ledger.Take(SmsLedger.PerUser, Subject(order.UserId), SmsLedger.Day, int.MaxValue, now, ct);
            await ledger.Take(
                SmsLedger.PerRecipient,
                order.Destination,
                SmsLedger.Day,
                int.MaxValue,
                now,
                ct
            );
        }
        await Reserve(attempt, message, 1, ct);
        await transaction.CommitAsync(ct);
        return new(
            new(
                line.Phone,
                line.ServiceSid,
                number,
                key.OpenBody(message.Id, message.Body),
                attempt.Reference,
                Validity(order.ExpiresUtc - now)
            ),
            attempt,
            line.ServiceSid
        );
    }

    private async Task<DispatchRules.Facts> Read(
        MessagesDbContext db,
        DispatchEntry order,
        MessageEntry message,
        LineEntry line,
        string number,
        bool active,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var control = order.Use == SmsPolicy.Control;
        var owner = message.Leg == MessageEntry.Owner;
        var installation = await db.Installations.AsNoTracking().SingleOrDefaultAsync(ct);
        // Read again under the lock, because the number can leave the user in between.
        var assignment = await db
            .Assignments.AsNoTracking()
            .SingleAsync(row => row.Id == order.AssignmentId, ct);
        var phone = await store.Phone(db, ct);
        var thread =
            message.ConversationId == null
                ? null
                : await db
                    .Conversations.AsNoTracking()
                    .SingleAsync(row => row.Id == message.ConversationId, ct);
        var item = thread == null ? null : await threads.About(db, thread, ct);
        // The owner's own phone gets what they agreed to and nothing else.
        var agreed = control || await store.Consented(db, line, order.Destination, order.Purpose, ct);
        var free = thread is { ItemKind: null };
        var permission =
            agreed ? Permission.Consent
            : owner ? Permission.Missing
            : ConsentRules.Within(await store.Permission(db, line, order.Destination, ct), free);
        return new(
            NowUtc: now,
            ExpiresUtc: order.ExpiresUtc,
            Active: active,
            SameProvider: order.Provider == policy.Provider,
            Stopped: policy.Stopped,
            Held: installation == null || installation.HeldUtc != null,
            CaughtUp: !policy.Live || control || installation?.InboundCheckedUtc > now - MaxGap,
            FeatureOn: policy.Allows(order.Use)
                && (policy.ResponsibilityOn || permission != Permission.Responsibility),
            UseCovered: policy.Covers(order.Use),
            CountryCovered: policy.CoversCountry(PhoneRules.Country(number, today)),
            AssignmentOpen: assignment.EndedUtc == null,
            AssignmentSuspended: assignment.SuspendedUtc != null,
            LineReady: line.Status == LineEntry.Active
                && (
                    line.Provider == LineEntry.Simulated
                    || (line.OptOutReady && line.Registration is LineEntry.Approved or LineEntry.NotRequired)
                ),
            // An admin can add a service number that was the phone of a person before, and the user can block somebody whom
            // they answered a moment ago.
            SamePhone: !await db.Lines.AnyAsync(row => row.Phone == number, ct)
                && (
                    control
                    || (
                        owner
                            ? phone?.Digest == order.Destination
                            : await db.Participants.AnyAsync(
                                row =>
                                    row.Id == message.ParticipantId
                                    && row.Digest == order.Destination
                                    && row.RemovedUtc == null
                                    && row.BlockedUtc == null,
                                ct
                            )
                    )
                ),
            Paused: !control && owner && phone?.PausedUtc != null,
            // Titles and names on the owner's own phone are a choice of their own.
            Consented: control
                || ConsentRules.Allows(permission)
                    && (
                        !owner
                        || !message.IncludeTitle
                        || await store.Consented(db, line, order.Destination, SmsPurposes.Previews, ct)
                    ),
            Suppressed: !control && await store.Suppressed(db, line, order.Destination, ct),
            // A reminder and an invitation speak of the record as it was, and nobody needs them after it is complete. An
            // answer and a notice hold only what people wrote. They go on for as long as the conversation is open.
            SameItem: control
                || message.Kind switch
                {
                    MessageEntry.Notification => true,
                    MessageEntry.Text => free || (item != null && items.Facts(item) == order.Facts),
                    _ => item is { Completed: false } && items.Facts(item) == order.Facts,
                },
            ThreadOpen: control || (thread?.State == ConversationEntry.Open && thread.ExpiresUtc > now),
            QuietUntilUtc: control ? null : await QuietUntil(db, message, phone, owner, now, ct),
            WithinBudget: control
                || await SmsLedger.Spent(db, order.Provider, today, ct) + message.EstimateMicros
                    <= policy.BudgetMicros,
            WithinDailyLimits: control
                || order.Attempts > 0
                || (
                    await SmsLedger.Count(
                        db,
                        SmsLedger.PerUser,
                        Subject(order.UserId),
                        SmsLedger.Day,
                        now,
                        ct
                    ) < policy.UserDaily
                    && await SmsLedger.Count(
                        db,
                        SmsLedger.PerRecipient,
                        order.Destination,
                        SmsLedger.Day,
                        now,
                        ct
                    ) < policy.RecipientDaily
                ),
            NextDayUtc: SmsLedger.Window(now, SmsLedger.Day) + SmsLedger.Day
        );
    }

    // The owner's phone keeps the hours that the owner chose. A participant gets nothing in the evening and the night,
    // unless they wrote within the last hour and wait for the answer.
    private async Task<DateTimeOffset?> QuietUntil(
        MessagesDbContext db,
        MessageEntry message,
        PhoneEntry? phone,
        bool owner,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        if (phone == null)
        {
            return null;
        }
        var zone = LocalTime.Find(phone.Zone) ?? TimeZoneInfo.Utc;
        if (owner)
        {
            return QuietRules.End(now, phone.QuietFrom, phone.QuietTo, zone);
        }
        var since = now - Exchange;
        return
            QuietRules.End(now, QuietRules.ParticipantFrom, QuietRules.ParticipantTo, zone) is { } end
            && !await db.Messages.AnyAsync(
                row =>
                    row.ConversationId == message.ConversationId
                    && row.Direction == MessageEntry.In
                    && row.Leg == MessageEntry.Participant
                    && row.CreatedUtc > since,
                ct
            )
            ? end
            : null;
    }

    private async Task Postpone(
        MessagesDbContext db,
        IQueryable<DispatchEntry> mine,
        MessageEntry message,
        DispatchRules.Verdict verdict,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        if (verdict.State == null)
        {
            var again = verdict.AgainUtc!.Value;
            if (
                await mine.ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.State, DispatchEntry.Queued)
                            .SetProperty(row => row.NotBeforeUtc, again)
                            .SetProperty(row => row.ClaimId, (Guid?)null),
                    ct
                ) == 1
            )
            {
                await db
                    .Messages.Where(row => row.Id == message.Id && row.Reason != verdict.Reason)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.Reason, verdict.Reason), ct);
            }
            return;
        }
        if (
            await mine.ExecuteUpdateAsync(set => set.SetProperty(row => row.State, DispatchEntry.Done), ct)
            == 0
        )
        {
            return;
        }
        await End(db, message, verdict.State, verdict.Reason, now, ct);
    }

    // The message will not go, and the owner sees that a participant got nothing.
    private static async Task End(
        MessagesDbContext db,
        MessageEntry message,
        string state,
        string? reason,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        await db
            .Messages.Where(row => row.Id == message.Id)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, state)
                        .SetProperty(row => row.Reason, reason)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
        if (message.Leg == MessageEntry.Participant && message.ConversationId != null)
        {
            await db
                .Conversations.Where(row => row.Id == message.ConversationId)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.NeedsReview, true), ct);
        }
    }

    // The provider certainly did not take it. It is offered again only when that can help, and a few times at most.
    private async Task Refuse(
        MessagesDbContext db,
        Guid id,
        Ready ready,
        SendResult.Refused refused,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        var order = await db.Dispatches.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        var message = await db.Messages.AsNoTracking().SingleAsync(row => row.Id == id, ct);
        await Reserve(ready.Attempt, message, -1, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockAttempt(ready.Attempt.Id, ct);
        await db
            .Attempts.Where(row => row.Id == ready.Attempt.Id)
            .ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.Status, AttemptEntry.Rejected)
                        .SetProperty(row => row.ErrorCode, refused.Code)
                        .SetProperty(row => row.Settled, true)
                        .SetProperty(row => row.NextCheckUtc, (DateTimeOffset?)null)
                        .SetProperty(row => row.UpdatedUtc, now),
                ct
            );
        db.Transitions.Add(
            new()
            {
                Id = Guid.NewGuid(),
                UserId = order.UserId,
                AttemptId = ready.Attempt.Id,
                Status = AttemptEntry.Rejected,
                Source = TransitionEntry.Request,
                ErrorCode = refused.Code,
                TimeUtc = now,
            }
        );
        await db.SaveChangesAsync(ct);
        var mine = db.Dispatches.Where(row => row.Id == id && row.State == DispatchEntry.Sending);
        if (
            refused.Retry
            && RetryRules.AfterRefusal(order.Attempts) is { } wait
            && now + wait < order.ExpiresUtc
        )
        {
            await mine.ExecuteUpdateAsync(
                set =>
                    set.SetProperty(row => row.State, DispatchEntry.Queued)
                        .SetProperty(row => row.NotBeforeUtc, now + wait)
                        .SetProperty(row => row.ClaimId, (Guid?)null),
                ct
            );
            await db
                .Messages.Where(row => row.Id == id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Reason, "retrying"), ct);
        }
        else
        {
            await mine.ExecuteUpdateAsync(set => set.SetProperty(row => row.State, DispatchEntry.Done), ct);
            var reason = StatusRules.Reason(refused.Code) ?? "provider_error";
            await End(
                db,
                message,
                reason == "opted_out" ? MessageStates.Suppressed : MessageStates.Failed,
                reason,
                now,
                ct
            );
            if (reason == "opted_out")
            {
                await SmsOptOuts.Refused(db, order.Provider, ready.ServiceSid, order.Destination, now, ct);
            }
        }
        await transaction.CommitAsync(ct);
    }

    // Sign is 1 to keep the estimate of a message from the budget and -1 to give it back.
    private async Task Reserve(AttemptEntry attempt, MessageEntry message, int sign, CancellationToken ct)
    {
        var day = DateOnly.FromDateTime(attempt.CreatedUtc.UtcDateTime);
        foreach (
            var (category, micros) in new[]
            {
                (UsageEntry.Outbound, attempt.OutboundMicros),
                (UsageEntry.Carrier, attempt.CarrierMicros),
            }
        )
        {
            await ledger.Estimate(
                day,
                attempt.Provider,
                category,
                message.Currency,
                sign * message.Segments,
                sign * micros,
                ct
            );
        }
    }

    // The provider drops a message that waits longer, so a reminder never arrives after it stopped being useful.
    private TimeSpan Validity(TimeSpan left)
    {
        var time = left < policy.Validity ? left : policy.Validity;
        return time < TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) : time;
    }

    private string Subject(Guid user) => MessageDigests.Subject(digest, user.ToString("N"));
}
