using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Persistence;

// A conversation can have only additional links, for example a text from somebody who wrote first.
internal static class ConversationLinks
{
    public static IQueryable<ConversationEntry> Linked(
        MessagesDbContext db,
        IQueryable<ConversationEntry> rows
    ) =>
        rows.Where(row =>
            row.ItemId != null
            || db.Links.Any(link => link.UserId == row.UserId && link.ConversationId == row.Id)
        );

    public static Task<bool> HasLink(MessagesDbContext db, ConversationEntry thread, CancellationToken ct) =>
        thread.ItemId != null
            ? Task.FromResult(true)
            : db.Links.AnyAsync(link => link.ConversationId == thread.Id, ct);
}
