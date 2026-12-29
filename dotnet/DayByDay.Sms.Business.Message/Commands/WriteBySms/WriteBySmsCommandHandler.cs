using DayByDay.Models.Sms.Constants;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Receive;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.DbContext;
using DayByDay.Sms.Common.Persistence.Encryption;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.WriteBySms;

// The words wait in the conversation. They go to the owner alone and are never read as a command of the owner. A
// confirmation marks the conversation. The appointment itself never changes because of a text.
// A text that answers no open conversation starts a free one, and its sender joins the list of people. Only somebody whom the
// owner texted before is told on the owner's own phone and waits for a review, so that nobody else can make it ring.
internal sealed class WriteBySmsCommandHandler(
    SmsStore store,
    SmsReceipts receipts,
    SmsItems items,
    SmsThreads threads,
    SmsNotices notices,
    SmsHistory history,
    TimeProvider clock
) : IRequestHandler<WriteBySmsCommand, bool>
{
    // People who write first fill at most half of the list, so that nobody can keep the owner from texting somebody new.
    private const int MaxListed = SmsLimits.MaxParticipants / 2;

    public async Task<bool> Handle(WriteBySmsCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await receipts.Open(db, command.ReceiptId, ct) is not { } letter)
        {
            return false;
        }
        var now = clock.GetUtcNow();
        var route = await store.Current(db, ct);
        var participant = await db.Participants.SingleOrDefaultAsync(
            row => row.Digest == letter.Receipt.Sender && row.RemovedUtc == null,
            ct
        );
        var thread = await Answered(db, command.Target, participant, now, ct);
        var expected =
            thread != null
            || (route != null && await store.Introduced(db, route.Line, letter.Receipt.Sender, ct));
        if (thread == null)
        {
            string? problem = null;
            if (route == null || route.Assignment.Id != letter.Receipt.AssignmentId)
            {
                problem = "number_changed";
            }
            else if (participant == null)
            {
                (participant, problem) = await Meet(db, letter, now, ct);
            }
            if (problem != null)
            {
                await receipts.Review(db, letter, problem, null, ct);
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return true;
            }
            thread = await threads.OpenFree(db, letter.Key, route!, participant, ct);
        }
        var item = await threads.About(db, thread, ct);
        // Nobody confirms a time that the last message did not tell them, or something else that the user linked.
        var confirms = command.Confirms && item != null && items.Facts(item) == thread.Facts;
        var file = letter.Payload.Files > 0;
        receipts.Keep(
            db,
            letter,
            confirms ? MessageEntry.Confirm : MessageEntry.Answer,
            MessageEntry.Participant,
            thread,
            participant!.Id,
            file ? "file" : null,
            command.Target?.Read ?? false
        );
        SmsThreads.Extend(thread, now);
        thread.Unread++;
        if (confirms)
        {
            thread.ConfirmedUtc = now;
        }
        else
        {
            thread.NeedsReview |= expected || file;
        }
        if (route != null && expected)
        {
            await notices.Add(db, letter, route, thread, participant, confirms, ct);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            confirms ? "sms_confirm" : "sms_answer",
            item,
            "Text message",
            null,
            confirms ? "A participant confirmed"
                : expected ? "A participant wrote"
                : "Somebody wrote"
        );
        return true;
    }

    // The open conversation that the text answers, or null when there is none any more.
    private static async Task<ConversationEntry?> Answered(
        SmsDbContext db,
        SmsTarget? target,
        ParticipantEntry? participant,
        DateTimeOffset now,
        CancellationToken ct
    ) =>
        target == null || participant == null
            ? null
            : await db.Conversations.SingleOrDefaultAsync(
                row =>
                    row.Id == target.ThreadId
                    && row.ParticipantId == participant.Id
                    && row.State == ConversationEntry.Open
                    && row.ExpiresUtc > now,
                ct
            );

    // Puts the sender on the list, or says why that is not possible. A company that writes under a name has one already.
    private async Task<(ParticipantEntry? Participant, string? Problem)> Meet(
        SmsDbContext db,
        SmsReceipts.Letter letter,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        if (letter.Payload.From is not { } number)
        {
            return (null, "closed");
        }
        if (await db.Participants.CountAsync(row => row.RemovedUtc == null, ct) >= MaxListed)
        {
            return (null, "list_full");
        }
        var id = Guid.NewGuid();
        var added = new ParticipantEntry
        {
            Id = id,
            UserId = db.UserScope,
            Name = letter.Key.SealName(id, number.Any(char.IsLetter) ? number : ""),
            Number = letter.Key.SealNumber(id, number),
            Digest = letter.Receipt.Sender,
            Language = WordingRules.English,
            Version = 1,
            CreatedUtc = now,
            UpdatedUtc = now,
        };
        db.Participants.Add(added);
        await db.SaveChangesAsync(ct);
        return (added, null);
    }
}
