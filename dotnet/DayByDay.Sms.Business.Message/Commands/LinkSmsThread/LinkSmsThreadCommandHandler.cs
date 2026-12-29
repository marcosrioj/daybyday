using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Sms.Constants;
using DayByDay.Sms.Business.Message.Compose;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Business.Message.Persistence;
using DayByDay.Sms.Business.Message.Recording;
using DayByDay.Sms.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Sms.Business.Message.Commands.LinkSmsThread;

// Puts one more task or event next to the one with which a conversation began, or takes it away. Nothing is sent, and an
// approval that the user already has stays good: the messages, a confirmation and the time that the person was told are
// about the first one. A free conversation has no first one, and any of its links can go. A closed conversation can be
// linked too, because it stays readable.
internal sealed class LinkSmsThreadCommandHandler(
    SmsStore store,
    SmsItems items,
    SmsHistory history,
    TimeProvider clock
) : IRequestHandler<LinkSmsThreadCommand, bool>
{
    public async Task<bool> Handle(LinkSmsThreadCommand command, CancellationToken ct)
    {
        // A link to something that was deleted can still be taken away.
        var item = await items.Find(command.ItemKind, command.ItemId, ct);
        if (command.Linked && item == null)
        {
            throw new ApiErrorException("sms_item_missing", 404);
        }
        if (command.Linked && item!.Series)
        {
            throw new ApiErrorException("sms_occurrence_required", 409);
        }
        var id = item?.Id ?? command.ItemId;
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var thread = await db.Conversations.SingleOrDefaultAsync(row => row.Id == command.ThreadId, ct)
            ?? throw new ApiErrorException("sms_conversation_missing", 404);
        // The reminders of one item are about that item only. The user's own notes are about anything.
        if (thread is { Kind: ConversationEntry.Personal, ItemKind: not null })
        {
            throw new ApiErrorException("sms_own_conversation", 409);
        }
        if (thread.ItemKind == command.ItemKind && thread.ItemId == id)
        {
            return command.Linked ? true : throw new ApiErrorException("sms_first_item", 409);
        }
        var link = await db.Links.SingleOrDefaultAsync(
            row => row.ConversationId == thread.Id && row.ItemKind == command.ItemKind && row.ItemId == id,
            ct
        );
        if (link != null == command.Linked)
        {
            return true;
        }
        if (link != null)
        {
            db.Links.Remove(link);
        }
        else
        {
            if ((await items.Linked(db, [thread.Id], ct))[thread.Id].Count() >= SmsLimits.MaxLinks)
            {
                throw new ApiErrorException("sms_link_limit", 409);
            }
            var now = clock.GetUtcNow();
            db.Links.Add(
                new()
                {
                    UserId = db.UserScope,
                    ConversationId = thread.Id,
                    ItemKind = item!.Kind,
                    ItemId = item.Id,
                    CreatedUtc = now,
                }
            );
            // An answer about a later appointment still finds the conversation. One whose time is over stays over.
            if (thread.State == ConversationEntry.Open && thread.ExpiresUtc > now)
            {
                SmsThreads.Extend(thread, SmsThreads.End(item.EndUtc, item.StartUtc, item.Date));
            }
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        if (item != null)
        {
            await history.Record(
                "sms_link",
                item,
                "Text conversation",
                command.Linked ? "Not linked" : "Linked",
                command.Linked ? "Linked" : "Not linked"
            );
        }
        return true;
    }
}
