using DayByDay.Models.Sms.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.PlanSmsReminder;

// The task or event is the only source of the time. Each look computes it anew, so an edit, a completion or a deletion
// changes or ends the reminder without a second calendar that could disagree.
internal sealed class PlanSmsReminderCommandHandler(
    SmsStore store,
    SmsPolicy policy,
    SmsItems items,
    SmsThreads threads,
    SmsOutbox outbox,
    SmsRoutes routes,
    IUserDirectory users,
    TimeProvider clock
) : IRequestHandler<PlanSmsReminderCommand, bool>
{
    // An edit of the record is noticed within these times. The last one is for a reminder that has nothing to send now.
    private static readonly TimeSpan Near = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Far = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Idle = TimeSpan.FromMinutes(15);

    // How long a reminder whose item is over still waits for a new time.
    private static readonly TimeSpan Over = TimeSpan.FromDays(7);

    public async Task<bool> Handle(PlanSmsReminderCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var reminder = await db.Reminders.SingleOrDefaultAsync(
            row => row.Id == command.ReminderId && row.State == ReminderEntry.Active && row.CheckUtc <= now,
            ct
        );
        if (reminder == null)
        {
            return false;
        }
        var ordered = await Plan(db, reminder, now, ct);
        reminder.Version++;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return ordered;
    }

    private async Task<bool> Plan(
        SmsDbContext db,
        ReminderEntry reminder,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        if (await items.Find(reminder.ItemKind, reminder.ItemId, ct) is not { } item)
        {
            await Stop(db, reminder, ct);
            reminder.State = ReminderEntry.Ended;
            return Wait(reminder, null, "item_removed", Idle, now);
        }
        var phone = await store.Phone(db, ct);
        var route = await store.Current(db, ct);
        if (phone == null || route == null)
        {
            return Wait(reminder, null, phone == null ? "no_phone" : "no_number", Idle, now);
        }
        // Consent that was given again starts anew, so nothing from before it is sent.
        var consent = await store.Latest(db, route.Line, phone.Digest, SmsPurposes.Reminders, ct);
        var since =
            consent is { Granted: true } && consent.RecordedUtc > reminder.CreatedUtc
                ? consent.RecordedUtc
                : reminder.CreatedUtc;
        var settings = SmsReminders.Settings(phone, reminder);
        var plan = ReminderRules.Next(item, settings, since, reminder.AnnouncedUtc, reminder.SnoozedUtc, now);
        if (plan.Reason == ReminderRules.Announced && await Outdated(db, reminder, item, ct))
        {
            // It is the same reminder again, with what the record says now.
            plan = ReminderRules.Next(item, settings, since, reminder.AnnouncedUtc, now, now);
        }
        if (plan.DueUtc is not { } due)
        {
            if (item.Completed)
            {
                await Stop(db, reminder, ct);
            }
            if (reminder.Reason == plan.Reason && reminder.UpdatedUtc < now - Over)
            {
                reminder.State = ReminderEntry.Ended;
            }
            return Wait(reminder, null, plan.Reason, Idle, now);
        }
        if (due > now)
        {
            var next = due - now < TimeSpan.FromDays(1) ? Near : Far;
            return Wait(reminder, due, null, due - now < next ? due - now : next, now);
        }
        if (await Problem(db, phone, route, ct) is { } problem)
        {
            return Wait(reminder, due, problem, Near, now);
        }
        await Order(db, reminder, item, phone, route, plan, now, ct);
        return true;
    }

    // Whether the last text did not go out, because the record changed while it waited.
    private async Task<bool> Outdated(
        SmsDbContext db,
        ReminderEntry reminder,
        SmsItem item,
        CancellationToken ct
    )
    {
        var facts = items.Facts(item);
        return await db
            .Dispatches.Where(row =>
                row.Id == reminder.MessageId && row.State != DispatchEntry.Sending && row.Facts != facts
            )
            .Join(
                db.Messages.Where(row =>
                    row.State == SmsStates.Pending
                    || (row.State == SmsStates.Cancelled && row.Reason == "item_changed")
                ),
                order => order.Id,
                message => message.Id,
                (order, message) => order
            )
            .AnyAsync(ct);
    }

    // What keeps a due reminder from being written. It is looked at again until the reminder is of no use any more.
    private async Task<string?> Problem(
        SmsDbContext db,
        PhoneEntry phone,
        SmsStore.Route route,
        CancellationToken ct
    ) =>
        policy.Stopped ? "stopped"
        : !policy.RemindersOn || !policy.Covers(SmsPolicy.Reminders) ? "not_enabled"
        : await users.Find(store.UserId, ct) == null ? "account_disabled"
        : phone.PausedUtc != null ? "paused"
        : await store.Suppressed(db, route.Line, phone.Digest, ct) ? "opted_out"
        : !phone.Reminders || !await store.Consented(db, route.Line, phone.Digest, SmsPurposes.Reminders, ct)
            ? "reminders_off"
        : null;

    private async Task Order(
        SmsDbContext db,
        ReminderEntry reminder,
        SmsItem item,
        PhoneEntry phone,
        SmsStore.Route route,
        ReminderRules.Plan plan,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var key = await store.Key(ct);
        var thread = await threads.Open(db, key, route, item, null, ct);
        // An earlier reminder of the same item that still waits would come together with this one.
        await routes.Cancel(
            db,
            new(Conversation: thread.Id, Kind: MessageEntry.Reminder),
            SmsStates.Cancelled,
            "replaced",
            ct
        );
        var commands =
            phone.Commands
            && policy.ActionsOn
            && await store.Consented(db, route.Line, phone.Digest, SmsPurposes.Commands, ct);
        var title =
            phone.Previews && await store.Consented(db, route.Line, phone.Digest, SmsPurposes.Previews, ct);
        var code = await outbox.Code(db, route, ct);
        var round = reminder.Round + 1;
        var message = outbox.Add(
            db,
            key,
            route,
            thread,
            new(
                $"reminder:{reminder.Id:N}:{round}",
                MessageEntry.Reminder,
                MessageEntry.Owner,
                key.OpenPhone(phone.Id, phone.Number),
                SmsPurposes.Reminders,
                SmsPolicy.Reminders,
                now,
                plan.ExpiresUtc!.Value
            ),
            WordingRules.Reminder(
                item,
                LocalTime.Find(phone.Zone) ?? TimeZoneInfo.Utc,
                code,
                title,
                item.Simple,
                commands,
                !await store.Introduced(db, route.Line, phone.Digest, ct)
            ),
            commands ? (code, CodeEntry.Item) : null
        );
        message.IncludeTitle = title;
        reminder.Round = round;
        reminder.AnnouncedUtc = plan.AboutUtc;
        reminder.SnoozedUtc = null;
        reminder.MessageId = message.Id;
        Wait(reminder, null, null, Near, now);
    }

    // Nothing about an item that is gone or complete is sent, and its codes end.
    private async Task Stop(SmsDbContext db, ReminderEntry reminder, CancellationToken ct)
    {
        var thread = await db
            .Conversations.Where(row =>
                row.Kind == ConversationEntry.Personal
                && row.State == ConversationEntry.Open
                && row.ItemKind == reminder.ItemKind
                && row.ItemId == reminder.ItemId
            )
            .Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(ct);
        if (thread != null)
        {
            await routes.End(db, new(Conversation: thread), SmsStates.Cancelled, "item_changed", ct);
        }
    }

    // Updated is when the plan last changed, which the look every few minutes does not.
    private static bool Wait(
        ReminderEntry reminder,
        DateTimeOffset? due,
        string? reason,
        TimeSpan time,
        DateTimeOffset now
    )
    {
        if (reminder.DueUtc != due || reminder.Reason != reason)
        {
            reminder.DueUtc = due;
            reminder.Reason = reason;
            reminder.UpdatedUtc = now;
        }
        reminder.CheckUtc = now + time;
        return false;
    }
}
