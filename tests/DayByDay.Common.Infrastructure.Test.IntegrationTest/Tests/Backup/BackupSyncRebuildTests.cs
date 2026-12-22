using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Operations.Business.Backup.Persistence;
using DayByDay.Planning.Common.Persistence.Entities;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;

public sealed class BackupSyncRebuildTests
{
    private static TaskEntry Task(
        string? externalId,
        string state,
        bool truncated = false,
        Guid? user = null,
        string provider = "google"
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = user ?? Guid.Empty,
            Title = "Task",
            Description = "",
            PushTruncated = truncated,
            CreatedUtc = DateTimeOffset.UtcNow,
            UpdatedUtc = DateTimeOffset.UtcNow,
            Version = 1,
            RemindersJson = "[]",
            LinksJson = "[]",
            Source = "web",
            SyncState = state,
            Provider = externalId == null ? null : provider,
            ExternalId = externalId,
            ExternalEtag = externalId != null && provider == "google" ? "e1" : null,
        };

    private static EventEntry Event(string? externalId, string state, string provider = "google") =>
        new()
        {
            Id = Guid.NewGuid(),
            Title = "Event",
            Description = "",
            Location = "",
            Visibility = "default",
            Transparency = "opaque",
            ReminderMode = "default",
            RemindersJson = "[]",
            AttendeesJson = "[]",
            Source = "web",
            SyncState = state,
            Provider = externalId == null ? null : provider,
            ExternalId = externalId,
            ExternalEtag = externalId != null && provider == "google" ? "e1" : null,
        };

    [Fact]
    public void ARestoreMakesEveryMatchedRecordWaitToBeComparedWithItsProviderAndNeverDropsALocalEdit()
    {
        var data = new PlanningBackup(
            [new("google", "account-1")],
            [
                new()
                {
                    Id = Guid.NewGuid(),
                    Title = "List",
                    SyncState = "synced",
                    ExternalId = "list-a",
                },
            ],
            [
                new()
                {
                    Id = Guid.NewGuid(),
                    Title = "Calendar",
                    Zone = "UTC",
                    SyncState = "synced",
                    ExternalId = "primary",
                },
            ],
            [
                Task("t1", "synced"),
                Task("t2", "pending_push"),
                Task("t3", "conflict"),
                Task("t4", "pending_pull"),
                Task(null, "local_only"),
                Task("t5", "synced", truncated: true),
                // An email is where it came from. No provider holds a copy.
                Task("a1@example.test", "local_only", provider: "gmail"),
                // The provider refused these for good, and the archive does not carry the refusal.
                Task(null, "conflict"),
                Task("a2@example.test", "conflict", provider: "gmail"),
            ],
            [],
            [
                Event("e1", "synced"),
                Event("e2", "conflict"),
                Event(null, "local_only"),
                Event("a1@example.test", "local_only", "gmail"),
                Event(null, "conflict"),
            ],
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
                "local_only",
                "local_only",
                "local_only",
            ],
            data.Tasks.Select(row => row.SyncState)
        );
        // A conflict loses its stored remote copy, so it waits to be pushed and is detected again by its etag. Without a
        // copy at the provider it waits to be created, or it would stay in conflict with nothing left to settle.
        Assert.Equal(
            ["pending_pull", "pending_push", "local_only", "local_only", "local_only"],
            data.Events.Select(row => row.SyncState)
        );
        // The provider still holds the shortened text, so the full one here is kept.
        Assert.Equal("t5", Assert.Single(data.Tasks, row => row.PushTruncated).ExternalId);
    }

    [Fact]
    public void TheArchiveCarriesNoSyncQueuePositionsOrChannels()
    {
        var user = Guid.NewGuid();
        var list = new TaskListEntry
        {
            Id = Guid.NewGuid(),
            UserId = user,
            Title = "List",
            SyncState = "synced",
            ExternalId = "list-a",
            CreatedUtc = DateTimeOffset.UtcNow,
            UpdatedUtc = DateTimeOffset.UtcNow,
            Version = 1,
        };
        var task = Task("t", "synced", user: user);
        task.ListId = list.Id;
        var archive = System.Text.Json.JsonDocument.Parse(
            BackupArchive.Encode(
                Backups.Empty(DateTimeOffset.UtcNow) with
                {
                    Planning = new([], [list], [], [task], [], [], [], []),
                }
            )
        );
        var planning = archive.RootElement.GetProperty("data").GetProperty("planning");
        Assert.Equal(
            ["accounts", "taskLists", "calendars", "tasks", "taskItems", "events", "attachments", "versions"],
            planning.EnumerateObject().Select(property => property.Name)
        );
        var text = planning.GetRawText();
        Assert.DoesNotContain("tokenHash", text);
        Assert.DoesNotContain("remoteJson", text);
    }
}
