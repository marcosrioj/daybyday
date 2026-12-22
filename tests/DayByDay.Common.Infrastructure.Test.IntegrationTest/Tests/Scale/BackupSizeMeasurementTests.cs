using System.Diagnostics;
using System.Text.Json;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Backup;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Common.Persistence.Entities;
using Xunit;
using Xunit.Abstractions;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Scale;

// Sizes a Settings archive of synthetic planning data and times its encode and decode near the 32 MiB limit. It needs
// no database and stays skipped unless ENV_MEASURE_SCALE=1. Run it with
//   ENV_MEASURE_SCALE=1 dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release --no-build \
//     --filter FullyQualifiedName~BackupSizeMeasurementTests --logger "console;verbosity=detailed"
public sealed class BackupSizeMeasurementTests(ITestOutputHelper output)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero);

    private static TaskEntry Task(Guid user, Guid list, int index) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = user,
            ListId = list,
            Title = $"Synthetic task {index} with a title of ordinary length",
            Description = string.Concat(Enumerable.Repeat("Notes for the task. ", 15)),
            Position = index * 1024L,
            RemindersJson = "[]",
            LinksJson = "[]",
            Source = "web",
            Version = 1,
            CreatedUtc = Now,
            UpdatedUtc = Now,
            ExternalId = "google-" + index,
            ExternalEtag = "\"etag-" + index + "\"",
            SyncState = "synced",
            LastSyncedUtc = Now,
        };

    private static EventEntry Event(Guid user, Guid calendar, int index) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = user,
            CalendarId = calendar,
            Title = $"Synthetic event {index}",
            Description = string.Concat(Enumerable.Repeat("Agenda line. ", 15)),
            Location = "Room 4",
            StartUtc = Now.AddDays(index),
            EndUtc = Now.AddDays(index).AddHours(1),
            Zone = "America/Vancouver",
            Visibility = "default",
            Transparency = "opaque",
            ReminderMode = "default",
            RemindersJson = "[]",
            AttendeesJson = "[]",
            Source = "web",
            Version = 1,
            CreatedUtc = Now,
            UpdatedUtc = Now,
            ExternalId = "event-" + index,
            ExternalEtag = "\"g" + index + "\"",
            SyncState = "synced",
            LastSyncedUtc = Now,
        };

    private static RecordVersionEntry Step(Guid user, TaskEntry task, int version) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = user,
            Kind = "task",
            RecordId = task.Id,
            RecordVersion = version,
            Operation = "update",
            OperationId = Guid.NewGuid(),
            Source = "web",
            BeforeJson = TaskStore.Snapshot(task, []),
            AfterJson = TaskStore.Snapshot(task, []),
            CreatedUtc = Now,
        };

    private static int Bytes<T>(T[] rows) =>
        JsonSerializer.SerializeToUtf8Bytes(rows, ArchiveJson.File).Length;

    [ScaleFact]
    public void MeasureTheArchiveSizeOfTasksEventsAndHistoryAgainstThe32MiBLimit()
    {
        var user = Guid.NewGuid();
        var list = Guid.NewGuid();
        var calendar = Guid.NewGuid();
        var tasks = Enumerable.Range(0, 1000).Select(index => Task(user, list, index)).ToArray();
        var events = Enumerable.Range(0, 1000).Select(index => Event(user, calendar, index)).ToArray();
        var steps = tasks.Select(task => Step(user, task, 2)).ToArray();
        var perTask = Bytes(tasks) / 1000.0;
        var perEvent = Bytes(events) / 1000.0;
        var perStep = Bytes(steps) / 1000.0;
        const double limit = 32 * 1024 * 1024;
        output.WriteLine(
            $"Per record: task {perTask:N0} B, event {perEvent:N0} B, history step {perStep:N0} B"
        );
        output.WriteLine(
            $"Fit in 32 MiB: {limit / perTask:N0} tasks alone, {limit / perEvent:N0} events alone, "
                + $"{limit / (perTask + perStep):N0} tasks with one history step each, "
                + $"{limit / (perTask + 3 * perStep):N0} tasks with three steps each"
        );

        // Fill an archive to about 90% of the limit and time the round trip.
        var count = (int)(limit * 0.9 / (perTask + perStep));
        var big = Enumerable.Range(0, count).Select(index => Task(user, list, index)).ToArray();
        var history = big.Select(task => Step(user, task, 2)).ToArray();
        var snapshot = Backups.Empty(Now) with
        {
            Planning = new(
                [],
                [
                    new()
                    {
                        Id = list,
                        UserId = user,
                        Title = "List",
                        Version = 1,
                        CreatedUtc = Now,
                        UpdatedUtc = Now,
                        SyncState = "synced",
                        ExternalId = "list-a",
                    },
                ],
                [],
                big,
                [],
                [],
                [],
                history
            ),
        };
        var watch = Stopwatch.StartNew();
        var bytes = BackupArchive.Encode(snapshot);
        var encode = watch.ElapsedMilliseconds;
        watch.Restart();
        var copy = BackupArchive.Decode(bytes);
        var decode = watch.ElapsedMilliseconds;
        output.WriteLine(
            $"{count:N0} tasks and {count:N0} history steps: {bytes.Length / 1048576.0:N1} MiB, "
                + $"encode {encode} ms, decode and validate {decode} ms, working set {Environment.WorkingSet / 1048576} MiB"
        );
        Assert.Equal(count, copy.Planning!.Tasks.Length);
    }
}
