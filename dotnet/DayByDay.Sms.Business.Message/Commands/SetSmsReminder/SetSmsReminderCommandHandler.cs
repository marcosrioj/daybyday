using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.SetSmsReminder;

// Turns the text reminder of one task, event or occurrence on or off. Only the wish is saved. The time comes from the
// record whenever it is needed.
internal sealed class SetSmsReminderCommandHandler(
    SmsStore store,
    SmsItems items,
    SmsRoutes routes,
    SmsHistory history,
    TimeProvider clock
) : IRequestHandler<SetSmsReminderCommand, bool>
{
    public async Task<bool> Handle(SetSmsReminderCommand command, CancellationToken ct)
    {
        var item = await items.Get(command.ItemKind, command.ItemId, ct);
        var request = command.Request;
        if (request.LeadMinutes is < 0 or > SmsLimits.MaxLead)
        {
            throw ApiErrorException.Rejected(
                "invalid_sms",
                "leadMinutes",
                $"Use 0 to {SmsLimits.MaxLead} minutes."
            );
        }
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var reminder = await db.Reminders.SingleOrDefaultAsync(
            row => row.ItemKind == item.Kind && row.ItemId == item.Id,
            ct
        );
        var before = reminder is { State: ReminderEntry.Active } ? Describe(reminder.LeadMinutes) : "Off";
        if (request.Enabled)
        {
            await TurnOn(db, item, reminder, request.LeadMinutes, ct);
        }
        else
        {
            await TurnOff(db, item, reminder, ct);
        }
        await transaction.CommitAsync(ct);
        var after = request.Enabled ? Describe(request.LeadMinutes) : "Off";
        if (before != after)
        {
            await history.Record("sms_reminder_update", item, "Text reminder", before, after);
        }
        return true;
    }

    private async Task TurnOn(
        SmsDbContext db,
        SmsItem item,
        ReminderEntry? reminder,
        int? lead,
        CancellationToken ct
    )
    {
        var now = clock.GetUtcNow();
        if (item.Series)
        {
            throw new ApiErrorException("sms_occurrence_required", 409);
        }
        if (item.Completed || !ReminderRules.HasTime(item))
        {
            throw new ApiErrorException(item.Completed ? "sms_item_completed" : "sms_no_time", 409);
        }
        var phone = await store.Phone(db, ct) ?? throw new ApiErrorException("sms_phone_required", 409);
        if (!phone.Reminders)
        {
            throw new ApiErrorException("sms_reminders_off", 409);
        }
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
                >= SmsLimits.MaxReminders
            )
            {
                throw new ApiErrorException("sms_reminder_limit", 409);
            }
            reminder = new()
            {
                Id = Guid.NewGuid(),
                UserId = db.UserScope,
                ItemKind = item.Kind,
                ItemId = item.Id,
                State = ReminderEntry.Active,
                CreatedUtc = now,
            };
            db.Reminders.Add(reminder);
        }
        reminder.LeadMinutes = lead;
        var plan = ReminderRules.Next(
            item,
            SmsReminders.Settings(phone, reminder),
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

    private async Task TurnOff(SmsDbContext db, SmsItem item, ReminderEntry? reminder, CancellationToken ct)
    {
        if (reminder == null)
        {
            return;
        }
        db.Reminders.Remove(reminder);
        await db.SaveChangesAsync(ct);
        if (await SmsThreads.Find(db, item, null, ct) is { } thread)
        {
            await routes.Cancel(db, new(Conversation: thread.Id), SmsStates.Cancelled, "reminder_off", ct);
        }
    }

    private static string Describe(int? lead) => lead is { } minutes ? $"On, {minutes} minutes before" : "On";
}
