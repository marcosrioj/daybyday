using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.RelayReply;

// Writing it on the verified phone, or in the user's own mailbox, is the approval to send these words to the participant of
// the conversation, from the same account. When something keeps the answer from being sent, it waits as a draft there.
internal sealed class RelayReplyCommandHandler(
    MessageStore store,
    Letters letters,
    MessageChannelSet channels,
    MessageHistory history
) : IRequestHandler<RelayReplyCommand, bool>
{
    public async Task<bool> Handle(RelayReplyCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await letters.Open(db, command.Arrival, ct) is not { } letter)
        {
            return false;
        }
        var channel = channels.Of(letter);
        var (match, problem) = await letters.Find(db, letter, command.Target, MessageOperations.Relay, ct);
        var participant =
            match == null
                ? null
                : await db.Participants.SingleOrDefaultAsync(
                    row => row.Id == match.Thread.ParticipantId && row.RemovedUtc == null,
                    ct
                );
        if (match != null && participant == null)
        {
            problem = "participant_removed";
        }
        if (
            match != null
            && (
                match.Thread.Channel != channel.Id
                || await db.Members.AnyAsync(
                    member =>
                        member.ConversationId == match.Thread.Id
                        && member.ParticipantId != match.Thread.ParticipantId,
                    ct
                )
            )
        )
        {
            problem = "changed";
        }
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
        var thread = match!.Thread;
        var kept = await channel.Relay(
            db,
            letter,
            match.Access,
            thread,
            match.Item,
            participant!,
            command.Words,
            ct
        );
        await letters.Keep(
            db,
            letter,
            MessageEntry.Reply,
            thread,
            null,
            kept == null ? MessageResults.Passed : MessageResults.Drafted,
            match.Item,
            ct,
            read: command.Target.Read
        );
        if (letter.Replay?.Existing != true && (kept != null || command.Target.Chosen))
        {
            await channel.Answer(
                db,
                letter.Key,
                letter.Receipt.Id,
                thread,
                (introduce, titles) =>
                    kept != null
                        ? WordingRules.Nothing(introduce)
                        : WordingRules.Passed(
                            WordingRules.When(
                                thread.StartUtc,
                                thread.ItemDate,
                                match.Access.Zone,
                                WordingRules.English
                            ),
                            WordingRules.Person(
                                letter.Key.OpenName(participant!.Id, participant.Name),
                                letter.Key.OpenAddress(participant.Id, participant.Address)
                            ),
                            titles
                        ),
                ct
            );
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            kept == null ? "messages_reply" : "messages_draft_create",
            match.Item,
            "Message",
            null,
            kept == null ? "Answer queued for a participant" : "Answer saved as a draft"
        );
        return true;
    }
}
