using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Persistence;

// Named marks of one user's sync with one provider, such as when it was last read.
internal static class SyncCursors
{
    public const string LastPull = "last_pull";
    public const string PullRequested = "pull_requested";

    // The account the linked records belong to.
    public const string Account = SyncCursorEntry.Account;

    // How many remote records the last pull left out because the user was at a limit. Each pull replaces them.
    public const string OverLimitTasks = "over_limit_tasks";
    public const string OverLimitEvents = "over_limit_events";

    // Set once the events that were copied before DayByDay read every kind of meeting link have theirs.
    public const string MeetingLinks = "meeting_links";

    public static async Task Set(
        IDbContextFactory<PlanningDbContext> factory,
        Guid userId,
        string provider,
        string name,
        string value,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await Put(db, userId, provider, name, value, now, ct);
        await db.SaveChangesAsync(ct);
    }

    // The same change in a context the caller saves.
    public static async Task Put(
        PlanningDbContext db,
        Guid userId,
        string provider,
        string name,
        string value,
        DateTimeOffset now,
        CancellationToken ct
    )
    {
        var row = await db.SyncCursors.FirstOrDefaultAsync(
            item => item.UserId == userId && item.Provider == provider && item.Name == name,
            ct
        );
        if (row == null)
        {
            db.SyncCursors.Add(
                new()
                {
                    UserId = userId,
                    Provider = provider,
                    Name = name,
                    Value = value,
                    UpdatedUtc = now,
                }
            );
        }
        else if (row.Value != value)
        {
            row.Value = value;
            row.UpdatedUtc = now;
        }
    }
}
