using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.FileReply;

// The words wait in the conversation. They go to the owner alone and are never read as a command of the owner. A
// confirmation marks the conversation. The appointment itself never changes because of a message.
// A message that answers no open conversation starts one of its own, and its sender joins the list of people. Only somebody
// whom the owner wrote to before waits for a review, so that nobody else can make the owner's phone ring.
internal sealed class FileReplyCommandHandler(
    MessageStore store,
    Letters letters,
    PlannerItems items,
    MessageThreads threads,
    MessageChannelSet channels,
    Outcomes outcomes,
    MessageHistory history,
    TimeProvider clock
) : IRequestHandler<FileReplyCommand, bool>
{
    public async Task<bool> Handle(FileReplyCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await letters.Open(db, command.Arrival, ct) is not { } letter)
        {
            return false;
        }
        var now = clock.GetUtcNow();
        var channel = channels.Of(letter);
        var participant = letter.Participant;
        var (target, confirming) = (command.Target, command.Confirms);
        var changed =
            target != null
            && !await letters.Counts(
                db,
                letter,
                target,
                confirming ? MessageOperations.Confirmations : null,
                ct
            );
        if (changed)
        {
            // The message goes where it would go without OpenAI, and says nothing about the appointment.
            (target, confirming) = (new(target!.Last ?? target.ThreadId), false);
        }
        var thread = await Answered(db, target, participant, now, ct);
        var expected = await channel.Expected(db, letter, thread, ct);
        var existing = letter.Replay?.Existing == true;
        if (existing && thread == null)
        {
            if (letter.Replay!.Reply.Result == null)
            {
                letter.Replay.Reply.End(
                    MessageResults.Filed,
                    changed || confirming ? "changed" : command.Missed
                );
            }
            return !confirming;
        }
        if (thread == null)
        {
            (thread, participant, var problem) = await channel.Begin(db, letter, ct);
            if (thread == null)
            {
                await letters.Review(db, letter, problem ?? "closed", null, ct);
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return true;
            }
        }
        var item = await threads.About(db, thread, ct);
        // Nobody confirms a time that the last message did not tell them, or something else that the user linked.
        var confirms = confirming && participant != null && item != null && items.Facts(item) == thread.Facts;
        if (confirming && letter.Protected(item, thread.ConfirmedUtc != null ? "already_performed" : null))
        {
            return true;
        }
        var file = letter.Files > 0;
        await letters.Keep(
            db,
            letter,
            confirms ? MessageEntry.Confirm : MessageEntry.Answer,
            thread,
            participant?.Id,
            confirms ? MessageResults.Confirmed : MessageResults.Filed,
            confirms ? item : null,
            ct,
            file && channel.Id == MessageChannels.Sms ? "file" : null,
            target?.Read ?? false,
            changed || confirming && !confirms ? "changed" : command.Missed,
            command.Asked && !changed
        );
        if (existing && !confirms)
        {
            return !confirming;
        }
        var announce = !existing && expected && participant != null;
        if (!confirming)
        {
            await outcomes.Wait(db, letter.Message, MessageStages.Sorting, ct, announce);
        }
        MessageThreads.Extend(thread, now);
        var home = (await Letters.Home(db, letter, thread, ct))!;
        if (letter.Replay == null)
        {
            home.Unread++;
        }
        if (confirms && participant != null)
        {
            thread.ConfirmedUtc = now;
            await db
                .Members.Where(row => row.ConversationId == thread.Id && row.ParticipantId == participant.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.ConfirmedUtc, now), ct);
        }
        else
        {
            home.NeedsReview |= expected || letter.Message.NeedsReview;
        }
        if (confirming && announce)
        {
            await channel.Announce(db, letter.Key, letter.Message, thread, ct);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (confirms || item != null || !channel.Frequent)
        {
            await history.Record(
                confirms ? "messages_confirm" : "messages_answer",
                item,
                "Message",
                null,
                confirms ? "A participant confirmed"
                    : expected ? "A participant wrote"
                    : "Somebody wrote"
            );
        }
        return true;
    }

    // The open conversation that the message answers, or null when there is none any more.
    private static async Task<ConversationEntry?> Answered(
        MessagesDbContext db,
        ReplyTarget? target,
        ParticipantEntry? participant,
        DateTimeOffset now,
        CancellationToken ct
    ) =>
        target == null || participant == null
            ? null
            : await db.Conversations.SingleOrDefaultAsync(
                row =>
                    row.Id == target.ThreadId
                    && (
                        row.ParticipantId == participant.Id
                        || db.Members.Any(member =>
                            member.ConversationId == row.Id && member.ParticipantId == participant.Id
                        )
                    )
                    && row.State == ConversationEntry.Open
                    && row.ExpiresUtc > now,
                ct
            );
}
