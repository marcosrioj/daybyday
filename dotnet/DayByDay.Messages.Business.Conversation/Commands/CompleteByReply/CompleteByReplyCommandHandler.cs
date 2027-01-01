using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Persistence;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Commands.CompleteByReply;

// Only the owner, only a task that is still what the reminder said, and only when completing it means one thing. A repeating
// task, one with open steps or one that belongs to another calendar is left for the owner to complete in DayByDay.
internal sealed class CompleteByReplyCommandHandler(
    MessageStore store,
    OperationContext operations,
    Letters letters,
    MessageChannelSet channels,
    TimeProvider clock,
    ITasksService tasks
) : IRequestHandler<CompleteByReplyCommand, bool>
{
    public async Task<bool> Handle(CompleteByReplyCommand command, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        if (await letters.Open(db, command.Arrival, ct) is not { } letter)
        {
            return false;
        }
        var channel = channels.Of(letter);
        var (match, problem) = await letters.Find(db, letter, command.Target, MessageOperations.Actions, ct);
        problem ??=
            !channel.ActionsOn ? "not_enabled"
            : !match!.Same ? "item_changed"
            : match.Item is not { Simple: true } ? "needs_sign_in"
            : null;
        if (letter.Protected(match?.Item, match?.Item?.Completed == true ? "already_performed" : null))
        {
            return true;
        }
        if (problem != null)
        {
            await letters.Review(db, letter, problem, match?.Thread, ct);
        }
        else
        {
            var item = match!.Item!;
            // It can be complete already, after an interruption or in DayByDay. Then there is nothing left to do.
            if (!item.Completed)
            {
                var now = clock.GetUtcNow();
                var processing = await MessageProcessing.Capture(
                    db,
                    letter.Message,
                    letter.Replay,
                    command.ReplyModel,
                    now,
                    ct,
                    completion: true
                );
                using var details = operations.Describe(processing.Fields(now));
                await tasks.SetCompletion(item.Id, new(item.Version, item.ListId!, item.Date, true), ct);
                if (letter.Replay != null)
                {
                    item = item with { Version = (await tasks.Find(item.Id, ct)).Etag };
                }
            }
            await letters.Keep(
                db,
                letter,
                MessageEntry.Done,
                match.Thread,
                null,
                MessageResults.Completed,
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
                    (_, titles) => WordingRules.Completed(item, match.Access.Zone, titles),
                    ct
                );
            }
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
