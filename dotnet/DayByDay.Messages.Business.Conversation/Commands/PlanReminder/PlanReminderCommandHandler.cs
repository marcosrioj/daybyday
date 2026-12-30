using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Reminders;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Security.Business.Session.Users.Abstractions;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.PlanReminder;

// The task or event is the only source of the time. Each look computes it anew, so an edit, a completion or a deletion
// changes or ends the reminder without a second calendar that could disagree.
internal sealed class PlanReminderCommandHandler(
    MessageStore store,
    PlannerItems items,
    ReminderChannelSet channels,
    MessageOrders orders,
    TimeProvider clock
) : IRequestHandler<PlanReminderCommand, bool>
{
    // An edit of the record is noticed within these times. The last one is for a reminder that has nothing to send now.
    private static readonly TimeSpan Near = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Far = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Idle = TimeSpan.FromMinutes(15);

    // How long a reminder whose item is over still waits for a new time.
    private static readonly TimeSpan Over = TimeSpan.FromDays(7);

    public async Task<bool> Handle(PlanReminderCommand command, CancellationToken ct)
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
        MessagesDbContext db,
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
        var channel = channels.Of(reminder.Channel);
        var (way, missing) = await channel.Find(db, reminder.MailboxId, ct);
        if (way == null)
        {
            return Wait(reminder, null, missing, Idle, now);
        }
        var since = way.SinceUtc > reminder.CreatedUtc ? way.SinceUtc.Value : reminder.CreatedUtc;
        var settings = way.Usual.Before(reminder.LeadMinutes);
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
        if (await channel.Problem(db, way, ct) is { } problem)
        {
            return Wait(reminder, due, problem, Near, now);
        }
        var round = reminder.Round + 1;
        var message = await channel.Write(db, way, item, plan, $"reminder:{reminder.Id:N}:{round}", ct);
        reminder.Round = round;
        reminder.AnnouncedUtc = plan.AboutUtc;
        reminder.SnoozedUtc = null;
        reminder.MessageId = message.Id;
        Wait(reminder, null, null, Near, now);
        return true;
    }

    // Whether the last message did not go out, because the record changed while it waited.
    private async Task<bool> Outdated(
        MessagesDbContext db,
        ReminderEntry reminder,
        PlannerItem item,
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
                    row.State == MessageStates.Pending
                    || (row.State == MessageStates.Cancelled && row.Reason == "item_changed")
                ),
                order => order.Id,
                message => message.Id,
                (order, message) => order
            )
            .AnyAsync(ct);
    }

    // Nothing about an item that is gone or complete is sent.
    private async Task Stop(MessagesDbContext db, ReminderEntry reminder, CancellationToken ct)
    {
        var thread = await db
            .Conversations.Where(row =>
                row.Kind == ConversationEntry.Personal
                && row.Channel == reminder.Channel
                && row.State == ConversationEntry.Open
                && row.ItemKind == reminder.ItemKind
                && row.ItemId == reminder.ItemId
            )
            .Select(row => (Guid?)row.Id)
            .FirstOrDefaultAsync(ct);
        if (thread != null)
        {
            await orders.Cancel(db, new(Conversation: thread), MessageStates.Cancelled, "item_changed", ct);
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
