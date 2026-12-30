using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Common.Persistence.Erasure;

// Deletes every row that one user owns, in the order of the foreign keys. It lives next to the tables, so that a new one is
// not forgotten. Who opted out, what was spent and which number wrote to which phone name no user and stay.
// The caller owns the transaction and scopes the context.
public static class MessageRows
{
    // Deletes these messages with everything that belongs to them. The names of their files in the object store come back, for
    // the caller to delete once this is saved.
    public static async Task<string[]> Delete(
        MessagesDbContext db,
        IReadOnlyCollection<Guid> messages,
        CancellationToken ct
    )
    {
        var files = new List<string>();
        foreach (var part in messages.Chunk(500))
        {
            files.AddRange(
                await db
                    .Emails.Where(row => part.Contains(row.Id) && row.ContentKey != null)
                    .Select(row => row.ContentKey!)
                    .ToArrayAsync(ct)
            );
            await Orders(db, part, ct);
            // Nothing is left to decide without the message. A line about a record still leads to it.
            await db
                .Notifications.Where(row =>
                    row.MessageId != null
                    && part.Contains(row.MessageId.Value)
                    && row.Kind == NotificationEntry.Decision
                )
                .ExecuteDeleteAsync(ct);
            await db.Messages.Where(row => part.Contains(row.Id)).ExecuteDeleteAsync(ct);
        }
        return [.. files];
    }

    // Takes back the orders of these messages, which certainly never went out.
    public static async Task Orders(
        MessagesDbContext db,
        IReadOnlyCollection<Guid> messages,
        CancellationToken ct
    )
    {
        await db
            .Transitions.Where(row =>
                db.Attempts.Any(attempt =>
                    attempt.Id == row.AttemptId && messages.Contains(attempt.DispatchId)
                )
            )
            .ExecuteDeleteAsync(ct);
        await db.Attempts.Where(row => messages.Contains(row.DispatchId)).ExecuteDeleteAsync(ct);
        await db.Dispatches.Where(row => messages.Contains(row.Id)).ExecuteDeleteAsync(ct);
    }

    public static async Task Clear(MessagesDbContext messages, CancellationToken ct)
    {
        await messages.Transitions.ExecuteDeleteAsync(ct);
        await messages.Attempts.ExecuteDeleteAsync(ct);
        await messages.Dispatches.ExecuteDeleteAsync(ct);
        await messages.Reminders.ExecuteDeleteAsync(ct);
        await messages.Notifications.ExecuteDeleteAsync(ct);
        await messages.Outcomes.ExecuteDeleteAsync(ct);
        await messages.Attachments.ExecuteDeleteAsync(ct);
        await messages.Emails.ExecuteDeleteAsync(ct);
        await messages.Messages.ExecuteDeleteAsync(ct);
        await messages.Members.ExecuteDeleteAsync(ct);
        await messages.Links.ExecuteDeleteAsync(ct);
        await messages.Conversations.ExecuteDeleteAsync(ct);
        await messages.Consents.ExecuteDeleteAsync(ct);
        await messages.Participants.ExecuteDeleteAsync(ct);
        await messages.Verifications.ExecuteDeleteAsync(ct);
        await messages.Phones.ExecuteDeleteAsync(ct);
        await messages.Receipts.ExecuteDeleteAsync(ct);
        await messages.Assignments.ExecuteDeleteAsync(ct);
        await messages.Imports.ExecuteDeleteAsync(ct);
        await messages.Mailboxes.ExecuteDeleteAsync(ct);
        await messages.Preferences.ExecuteDeleteAsync(ct);
    }
}
