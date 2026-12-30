using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Threads;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.KeepNote;

// Keeps the message among the owner's own notes, where OpenAI looks for a task or an event in it next. The words go to
// nobody else.
internal sealed class KeepNoteCommandHandler(
    MessageStore store,
    Letters letters,
    MessageChannelSet channels,
    Outcomes outcomes
) : IRequestHandler<KeepNoteCommand, bool>
{
    public async Task<bool> Handle(KeepNoteCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await letters.Open(db, command.ReceiptId, ct) is not { } letter)
        {
            return false;
        }
        var channel = channels.Of(letter);
        var (access, problem) = await channel.Allowed(db, letter, ct);
        if (problem != null)
        {
            await letters.Review(db, letter, problem, null, ct);
        }
        else
        {
            var thread = await channel.Notes(db, letter, access!, ct);
            await letters.Keep(
                db,
                letter,
                MessageEntry.Note,
                thread,
                null,
                MessageResults.Noted,
                null,
                ct,
                asked: command.Asked
            );
            await outcomes.Wait(db, letter.Message, MessageStages.Sorting, ct);
            MessageThreads.Extend(thread, letter.Receipt.CreatedUtc);
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
