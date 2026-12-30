using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Reminders;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.SetReminder;

// Turns the reminder of one task, event or occurrence on or off, by text message or by email. Only the wish is saved. The time
// comes from the record whenever it is needed.
internal sealed class SetReminderCommandHandler(
    MessageStore store,
    PlannerItems items,
    ReminderChannelSet channels,
    MessageOrders orders,
    MessageHistory history,
    TimeProvider clock
) : IRequestHandler<SetReminderCommand, bool>
{
    public async Task<bool> Handle(SetReminderCommand command, CancellationToken ct)
    {
        var item = await items.Get(command.ItemKind, command.ItemId, ct);
        var request = command.Request;
        if (request.LeadMinutes is < 0 or > MessageLimits.MaxLead)
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "leadMinutes",
                $"Use 0 to {MessageLimits.MaxLead} minutes."
            );
        }
        var channel = channels.Find(request.Channel)
            ?? throw ApiErrorException.Rejected("invalid_message", "channel", "Use sms or email.");
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var reminder = await db.Reminders.SingleOrDefaultAsync(
            row => row.Channel == channel.Id && row.ItemKind == item.Kind && row.ItemId == item.Id,
            ct
        );
        var before = reminder is { State: ReminderEntry.Active } ? Describe(reminder.LeadMinutes) : "Off";
        if (request.Enabled)
        {
            await TurnOn(db, channel, item, reminder, request, ct);
        }
        else
        {
            await TurnOff(db, reminder, ct);
        }
        await transaction.CommitAsync(ct);
        var after = request.Enabled ? Describe(request.LeadMinutes) : "Off";
        if (before != after)
        {
            await history.Record(
                "messages_reminder_update",
                item,
                channel.Id == MessageChannels.Sms ? "Text reminder" : "Email reminder",
                before,
                after
            );
        }
        return true;
    }

    private async Task TurnOn(
        MessagesDbContext db,
        IReminderChannel channel,
        PlannerItem item,
        ReminderEntry? reminder,
        MessageReminderRequestDto request,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        if (item.Series)
        {
            throw new ApiErrorException("message_occurrence_required", 409);
        }
        if (item.Completed || !ReminderRules.HasTime(item))
        {
            throw new ApiErrorException(item.Completed ? "message_record_completed" : "message_no_time", 409);
        }
        var way = await channel.Require(db, request.AccountId, ct);
        if (reminder is { State: ReminderEntry.Ended })
        {
            // It starts anew, so that nothing from before is announced.
            db.Reminders.Remove(reminder);
            await db.SaveChangesAsync(ct);
            reminder = null;
        }
        if (reminder == null)
        {
            if (
                await db.Reminders.CountAsync(row => row.State == ReminderEntry.Active, ct)
                >= MessageLimits.MaxReminders
            )
            {
                throw new ApiErrorException("message_reminder_limit", 409);
            }
            reminder = new()
            {
                Id = Guid.NewGuid(),
                UserId = db.UserScope,
                Channel = channel.Id,
                ItemKind = item.Kind,
                ItemId = item.Id,
                State = ReminderEntry.Active,
                CreatedUtc = now,
            };
            db.Reminders.Add(reminder);
        }
        reminder.MailboxId = way.MailboxId;
        reminder.LeadMinutes = request.LeadMinutes;
        var plan = ReminderRules.Next(
            item,
            way.Usual.Before(reminder.LeadMinutes),
            reminder.CreatedUtc,
            reminder.AnnouncedUtc,
            reminder.SnoozedUtc,
            now
        );
        reminder.DueUtc = plan.DueUtc;
        reminder.Reason = plan.Reason;
        reminder.CheckUtc = now;
        reminder.Version++;
        reminder.UpdatedUtc = now;
        await db.SaveChangesAsync(ct);
    }

    private async Task TurnOff(MessagesDbContext db, ReminderEntry? reminder, CancellationToken ct)
    {
        if (reminder == null)
        {
            return;
        }
        db.Reminders.Remove(reminder);
        await db.SaveChangesAsync(ct);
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
            await orders.Cancel(db, new(Conversation: thread), MessageStates.Cancelled, "reminder_off", ct);
        }
    }

    private static string Describe(int? lead) => lead is { } minutes ? $"On, {minutes} minutes before" : "On";
}
