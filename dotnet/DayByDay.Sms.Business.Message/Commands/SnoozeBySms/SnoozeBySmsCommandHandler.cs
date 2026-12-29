using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Provider;
using DayByDay.Sms.Business.Message.Receive;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.SnoozeBySms;

// It moves the reminder and nothing else. The task or event keeps its time. A reminder that would come after the start of
// its event helps nobody, so it is not planned.
internal sealed class SnoozeBySmsCommandHandler(
    SmsStore store,
    SmsReceipts receipts,
    SmsNotices notices,
    SmsPolicy policy,
    SmsHistory history,
    TimeProvider clock
) : IRequestHandler<SnoozeBySmsCommand, bool>
{
    public async Task<bool> Handle(SnoozeBySmsCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await receipts.Open(db, command.ReceiptId, ct) is not { } letter)
        {
            return false;
        }
        var now = clock.GetUtcNow();
        // The minutes count from when the person wrote, also when the message waited here.
        var later = letter.Receipt.CreatedUtc.AddMinutes(command.Minutes);
        later = later < now ? now : later;
        var (match, problem) = await receipts.Find(db, letter, command.Target, ct);
        problem ??=
            !policy.ActionsOn ? "not_enabled"
            : !match!.Same ? "item_changed"
            : match.Item == null ? "nothing_waits"
            : null;
        var item = problem == null ? match!.Item : null;
        var reminder =
            item == null
                ? null
                : await db.Reminders.SingleOrDefaultAsync(
                    row =>
                        row.ItemKind == item.Kind
                        && row.ItemId == item.Id
                        && row.State == ReminderEntry.Active,
                    ct
                );
        DateTimeOffset? due = null;
        if (reminder != null)
        {
            due = ReminderRules
                .Next(
                    item!,
                    SmsReminders.Settings(match!.Phone, reminder),
                    reminder.CreatedUtc,
                    reminder.AnnouncedUtc,
                    later,
                    now
                )
                .DueUtc;
        }
        problem ??=
            reminder == null ? "reminder_off"
            : due == null ? "too_late"
            : null;
        if (problem != null)
        {
            await receipts.Review(db, letter, problem, match?.Thread, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        reminder!.SnoozedUtc = later;
        reminder.DueUtc = due;
        reminder.Reason = null;
        reminder.CheckUtc = now;
        reminder.Version++;
        reminder.UpdatedUtc = now;
        receipts.Keep(
            db,
            letter,
            MessageEntry.Snooze,
            MessageEntry.Owner,
            match!.Thread,
            null,
            read: command.Target.Read
        );
        if (command.Target.Chosen)
        {
            var zone = LocalTime.Find(match.Phone.Zone) ?? TimeZoneInfo.Utc;
            await notices.Answer(
                db,
                letter.Key,
                letter.Receipt.Id,
                match.Route,
                match.Phone,
                match.Thread,
                (_, titles) => WordingRules.Snoozed(item!, zone, titles, due!.Value),
                ct
            );
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            "sms_snooze",
            item,
            "Text reminder",
            null,
            $"Again in {command.Minutes} minutes"
        );
        return true;
    }
}
