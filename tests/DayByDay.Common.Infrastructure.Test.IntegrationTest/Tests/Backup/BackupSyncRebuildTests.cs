using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Planning.Common.Persistence.Entities;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

public sealed class BackupSyncRebuildTests
{
    private static TaskEntry Task(
        string? googleId,
        string state,
        string description = "",
        Guid? user = null
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = user ?? Guid.Empty,
            Title = "Task",
            Description = description,
            CreatedUtc = DateTimeOffset.UtcNow,
            UpdatedUtc = DateTimeOffset.UtcNow,
            Version = 1,
            RemindersJson = "[]",
            LinksJson = "[]",
            Source = "web",
            SyncState = state,
            GoogleId = googleId,
        };

    private static EventEntry Event(string? googleId, string state, string description = "") =>
        new()
        {
            Id = Guid.NewGuid(),
            Title = "Event",
            Description = description,
            Location = "",
            Visibility = "default",
            Transparency = "opaque",
            ReminderMode = "default",
            RemindersJson = "[]",
            AttendeesJson = "[]",
            Source = "web",
            SyncState = state,
            GoogleId = googleId,
        };

    [Fact]
    public void ARestoreMakesEveryMatchedRecordWaitToBeComparedWithGoogleAndNeverDropsALocalEdit()
    {
        var long8k = new string('x', 8193);
        var data = new PlanningBackup(
            [
                new()
                {
                    Id = Guid.NewGuid(),
                    Title = "List",
                    SyncState = "synced",
                    GoogleId = "list-a",
                },
            ],
            [
                new()
                {
                    Id = Guid.NewGuid(),
                    Title = "Calendar",
                    Zone = "UTC",
                    SyncState = "synced",
                    GoogleId = "primary",
                },
            ],
            [
                Task("t1", "synced"),
                Task("t2", "pending_push"),
                Task("t3", "conflict"),
                Task("t4", "pending_pull"),
                Task(null, "local_only"),
                Task("t5", "synced", long8k),
                Task("t6", "synced", new string('y', 8192)),
            ],
            [],
            [Event("e1", "synced"), Event("e2", "conflict", long8k), Event(null, "local_only", long8k)],
            [],
            []
        );

        BackupDatabase.Rebuild(data);

        Assert.Equal("pending_pull", data.TaskLists[0].SyncState);
        Assert.Equal("pending_pull", data.Calendars[0].SyncState);
        Assert.Equal(
            [
                "pending_pull",
                "pending_push",
                "pending_push",
                "pending_pull",
                "local_only",
                "pending_pull",
                "pending_pull",
            ],
            data.Tasks.Select(row => row.SyncState)
        );
        // A conflict loses its stored Google copy, so it waits to be pushed and is detected again by its etag.
        Assert.Equal(
            ["pending_pull", "pending_push", "local_only"],
            data.Events.Select(row => row.SyncState)
        );
        // A long description of a linked record is flagged again, because the flag is never archived.
        Assert.Equal(
            [false, false, false, false, false, true, false],
            data.Tasks.Select(row => row.PushTruncated)
        );
        Assert.Equal([false, true, false], data.Events.Select(row => row.PushTruncated));
    }

    [Fact]
    public void TheArchiveCarriesNoSyncQueueCursorsChannelsOrTruncationFlags()
    {
        var user = Guid.NewGuid();
        var list = new TaskListEntry
        {
            Id = Guid.NewGuid(),
            UserId = user,
            Title = "List",
            SyncState = "synced",
            GoogleId = "list-a",
            CreatedUtc = DateTimeOffset.UtcNow,
            UpdatedUtc = DateTimeOffset.UtcNow,
            Version = 1,
        };
        var task = Task("t", "synced", user: user);
        task.ListId = list.Id;
        var archive = System.Text.Json.JsonDocument.Parse(
            BackupArchive.Encode(
                new BackupSnapshot(
                    DateTimeOffset.UtcNow,
                    [],
                    [],
                    [],
                    [],
                    null,
                    [],
                    new([list], [], [task], [], [], [], [])
                )
            )
        );
        var planning = archive.RootElement.GetProperty("data").GetProperty("planning");
        Assert.Equal(
            ["taskLists", "calendars", "tasks", "taskItems", "events", "attachments", "versions"],
            planning.EnumerateObject().Select(property => property.Name)
        );
        var text = planning.GetRawText();
        Assert.DoesNotContain("pushTruncated", text);
        Assert.DoesNotContain("tokenHash", text);
        Assert.DoesNotContain("remoteJson", text);
    }
}
