using DayByDay.Models.Planning.Dtos.Checklist;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

// Removing a user must leave none of their planning rows behind. The real host test found that no eraser covered the
// planning module, so a removed user's tasks, events and history stayed in the database while the privacy statement
// said they were deleted.
[Collection("planning")]
public sealed class PlanningEraserTests(PlanningDatabase database)
{
    private const string Zone = "America/Toronto";
    private static readonly DateOnly Monday = new(2026, 12, 21);

    private static DateTimeOffset Nine(DateOnly day) =>
        new DateTimeOffset(
            day.ToDateTime(new TimeOnly(9, 0)),
            TimeZoneInfo.FindSystemTimeZoneById(Zone).GetUtcOffset(day.ToDateTime(new TimeOnly(9, 0)))
        ).ToUniversalTime();

    // One user with a row in every planning table, including the ones that point at each other: a subtask under its
    // parent, a series with an edited occurrence, checklist items, an attachment and the sync state.
    private async Task Fill(PlanningHarness h)
    {
        var list = await h.Get<ITaskListService>().Create("Errands", default);
        var parent = await h.Tasks.Create(new(list, "Plan the trip", "", Monday, false), default);
        await h.Tasks.Create(new(list, "Book flights", "", Monday, false, ParentId: parent), default);
        await h.Get<ITaskChecklistService>().Add(parent, null, new("Passport"), default);
        await h.Get<IAttachmentService>().Add("task", parent, new("notes.txt", Text: "Receipts"), default);

        await h.Calendar.Create(
            new(
                Guid.NewGuid().ToString("N"),
                "Standup",
                "Notes",
                Zone,
                StartUtc: Nine(Monday),
                EndUtc: Nine(Monday).AddHours(1),
                Recurrence: "weekly",
                RecurrenceCount: 4
            ),
            default
        );
        var second = (await h.Calendar.List(Monday, Monday.AddDays(28), Zone, default)).Events[1];
        await h.Calendar.Update(
            second.Id,
            new(
                second.Etag,
                second.Id,
                "Standup (moved)",
                second.Description,
                Zone,
                StartUtc: second.StartUtc!.Value.AddHours(2),
                EndUtc: second.EndUtc!.Value.AddHours(2)
            ),
            default
        );

        await using var db = h.Db();
        db.SyncQueue.Add(
            new SyncQueueEntry
            {
                Id = Guid.NewGuid(),
                UserId = h.User.UserId,
                Provider = "google",
                Kind = "task",
                RecordId = Guid.NewGuid(),
                State = SyncQueueEntry.Queued,
                CreatedUtc = h.Clock.Now,
                UpdatedUtc = h.Clock.Now,
                NextAttemptUtc = h.Clock.Now,
            }
        );
        db.SyncCursors.Add(
            new SyncCursorEntry
            {
                UserId = h.User.UserId,
                Provider = "google",
                Name = "tasks",
                Value = "cursor",
                UpdatedUtc = h.Clock.Now,
            }
        );
        db.SyncChannels.Add(
            new SyncChannelEntry
            {
                Id = Guid.NewGuid(),
                UserId = h.User.UserId,
                Provider = "google",
                ResourceId = "resource",
                TokenHash = "hash",
                ExpiresUtc = h.Clock.Now.AddDays(1),
                CreatedUtc = h.Clock.Now,
            }
        );
        await db.SaveChangesAsync();
    }

    // Every planning table that names a user, found in the database itself so that a table added later is checked too.
    private async Task<Dictionary<string, long>> Counts(Guid user)
    {
        await using var connection = await database.Source!.OpenConnectionAsync();
        var tables = new List<string>();
        await using (var find = connection.CreateCommand())
        {
            find.CommandText = """
                SELECT c.table_name
                FROM information_schema.columns c
                JOIN information_schema.tables t
                  ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
                WHERE c.column_name = 'user_id' AND c.table_schema = 'planning'
                ORDER BY 1
                """;
            await using var reader = await find.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                tables.Add(reader.GetString(0));
            }
        }
        var counts = new Dictionary<string, long>();
        foreach (var table in tables)
        {
            await using var count = connection.CreateCommand();
            count.CommandText = $"SELECT count(*) FROM planning.{table} WHERE user_id = @user";
            count.Parameters.AddWithValue("user", user);
            counts[table] = (long)(await count.ExecuteScalarAsync())!;
        }
        return counts;
    }

    private static IUserDataEraser Planning(PlanningHarness h) =>
        h.Scope.ServiceProvider.GetServices<IUserDataEraser>().Single(eraser => eraser.Module == "planning");

    [PlanningFact]
    public async Task ErasingAUserRemovesEveryPlanningRowTheyOwnAndNoOneElses()
    {
        using var leaving = new PlanningHarness(database.Source!);
        using var staying = new PlanningHarness(database.Source!);
        await Fill(leaving);
        await Fill(staying);

        var before = await Counts(leaving.User.UserId);
        var kept = await Counts(staying.User.UserId);
        // Every table is filled, so an emptied table cannot pass for a table that was never written.
        Assert.Equal(10, before.Count);
        Assert.All(before, pair =>
            Assert.True(pair.Value > 0, $"{pair.Key} holds no row of the user to erase")
        );
        Assert.Equal(before, kept);

        await Planning(leaving).Erase(leaving.User.UserId, default);

        Assert.All(await Counts(leaving.User.UserId), pair => Assert.Equal(0, pair.Value));
        Assert.Equal(kept, await Counts(staying.User.UserId));
        // The other user's records still read back whole.
        Assert.Equal(2, (await staying.Tasks.List(default)).Tasks.Length);
    }

    [PlanningFact]
    public async Task ErasingTwiceOrAUserWithoutRowsChangesNothing()
    {
        using var leaving = new PlanningHarness(database.Source!);
        using var staying = new PlanningHarness(database.Source!);
        await Fill(leaving);
        await Fill(staying);
        var kept = await Counts(staying.User.UserId);

        await Planning(leaving).Erase(leaving.User.UserId, default);
        await Planning(leaving).Erase(leaving.User.UserId, default);
        await Planning(leaving).Erase(Guid.NewGuid(), default);

        Assert.All(await Counts(leaving.User.UserId), pair => Assert.Equal(0, pair.Value));
        Assert.Equal(kept, await Counts(staying.User.UserId));
    }
}
