using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email.Receive;

// Shows a change of the mailbox here at once, instead of after the next look. The next look finds the same.
internal sealed class EmailMarks(MessageStore store, TimeProvider clock)
{
    public async Task Apply(Guid mailbox, string? thread, string[] messages, string[] add, string[] remove)
    {
        await using var db = await store.Open(CancellationToken.None);
        var rows = await db
            .Emails.Where(row =>
                row.MailboxId == mailbox
                && (thread == null ? messages.Contains(row.ExternalId!) : row.ThreadId == thread)
            )
            .ToArrayAsync(CancellationToken.None);
        var now = clock.GetUtcNow();
        foreach (var row in rows)
        {
            EmailRows.Mark(row, add, added: true, now);
            EmailRows.Mark(row, remove, added: false, now);
        }
        await db.SaveChangesAsync(CancellationToken.None);
    }
}
