using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.SnoozeByReply;

// It moves the reminder and nothing else. The task or event keeps its time. A reminder that would come after the start of
// its event helps nobody, so it is not planned. The reminder is the one of the channel that the answer came on.
internal sealed class SnoozeByReplyCommandHandler(
    MessageStore store,
    Letters letters,
    MessageChannelSet channels,
    MessageHistory history,
    TimeProvider clock
) : IRequestHandler<SnoozeByReplyCommand, bool>
{
    public async Task<bool> Handle(SnoozeByReplyCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await letters.Open(db, command.Arrival, ct) is not { } letter)
        {
            return false;
        }
        var channel = channels.Of(letter);
        var now = clock.GetUtcNow();
        // The minutes count from when the person wrote, also when the message waited here.
        var later = letter.Receipt.CreatedUtc.AddMinutes(command.Minutes);
        later = later < now ? now : later;
        var (match, problem) = await letters.Find(db, letter, command.Target, MessageOperations.Actions, ct);
        problem ??=
            !channel.ActionsOn ? "not_enabled"
            : !match!.Same ? "item_changed"
            : match.Item == null ? "nothing_waits"
            : null;
        var item = problem == null ? match!.Item : null;
        var reminder =
            item == null
                ? null
                : await db.Reminders.SingleOrDefaultAsync(
                    row =>
                        row.Channel == channel.Id
                        && row.ItemKind == item.Kind
                        && row.ItemId == item.Id
                        && row.State == ReminderEntry.Active,
                    ct
                );
        DateTimeOffset? due = null;
        if (reminder != null && channel.Reminder(match!.Access, reminder) is { } settings)
        {
            due = ReminderRules
                .Next(item!, settings, reminder.CreatedUtc, reminder.AnnouncedUtc, later, now)
                .DueUtc;
        }
        problem ??=
            reminder == null ? "reminder_off"
            : due == null ? "too_late"
            : null;
        if (letter.Protected(match?.Item))
        {
            return true;
        }
        if (problem != null)
        {
            await letters.Review(db, letter, problem, match?.Thread, ct);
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
        await letters.Keep(
            db,
            letter,
            MessageEntry.Snooze,
            match!.Thread,
            null,
            MessageResults.Snoozed,
            item,
            ct,
            read: command.Target.Read
        );
        if (letter.Replay?.Existing != true && command.Target.Chosen)
        {
            await channel.Answer(
                db,
                letter.Key,
                letter.Receipt.Id,
                match.Thread,
                (_, titles) => WordingRules.Snoozed(item!, match.Access.Zone, titles, due!.Value),
                ct
            );
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            "messages_snooze",
            item,
            "Reminder",
            null,
            $"Again in {command.Minutes} minutes"
        );
        return true;
    }
}
