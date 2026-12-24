using System.Diagnostics;
using System.Globalization;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using DayByDay.Knowledge.Business.Question.Abstractions;
using DayByDay.Knowledge.Business.Question.Extensions;
using DayByDay.Knowledge.Common.Persistence.Encryption;
using DayByDay.Knowledge.Common.Persistence.Entities;
using DayByDay.Models.Knowledge.Dtos.Question;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Planning.Business.TaskItem.Extensions;
using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using DayByDay.Security.Business.Session.Extensions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Activity;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;
using Xunit.Abstractions;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Scale;

// Seeds a large synthetic collection of one user into a disposable PostgreSQL server, encrypted with their key as an
// installation keeps it, and times the queries, the writes and a change of the key. It stays skipped unless
// ENV_MEASURE_SCALE=1, so the ordinary suite is not slowed.
//
//   ENV_MEASURE_SCALE=1 dotnet test tests/DayByDay.Common.Infrastructure.Test.IntegrationTest -c Release \
//     --no-build --filter FullyQualifiedName~ScaleMeasurementTests --logger "console;verbosity=detailed"
//
// ENV_SCALE_QUESTIONS (default 100000), ENV_SCALE_ACTIVITY (default 200000) and ENV_SCALE_TASKS (default 20000)
// choose the sizes. Every record is synthetic. Results go to the test output and are not assertions about speed.
public sealed class ScaleFactAttribute : FactAttribute
{
    public ScaleFactAttribute()
    {
        if (!PlanningDatabase.Available)
        {
            Skip = "Needs PostgreSQL binaries in .tools/postgres or on PATH.";
        }
        else if (Environment.GetEnvironmentVariable("ENV_MEASURE_SCALE") != "1")
        {
            Skip = "Set ENV_MEASURE_SCALE=1 to seed a large collection and measure it.";
        }
    }
}

[Collection("planning")]
public sealed class ScaleMeasurementTests(PlanningDatabase database, ITestOutputHelper output)
{
    private static int Size(string name, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), out var value) && value > 0 ? value : fallback;

    private static readonly string[] Words =
    [
        "Reunião",
        "café",
        "planning",
        "invoice",
        "dentist",
        "workshop",
        "ação",
        "budget",
        "garden",
        "review",
    ];

    [ScaleFact]
    public async Task MeasureQuestionsTagsActivityAndTasks()
    {
        var questionCount = Size("ENV_SCALE_QUESTIONS", 100_000);
        var activityCount = Size("ENV_SCALE_ACTIVITY", 200_000);
        var taskCount = Size("ENV_SCALE_TASKS", 20_000);
        var source = database.Source!;
        var user = Guid.NewGuid();
        PlanningDatabase.AddUser(source, user);
        var key = (await TestKeys.Stored(source).Get(user, default))!;
        await using var services = new ServiceCollection()
            .AddSingleton(source)
            .AddSingleton(TimeProvider.System)
            .AddSingleton(new UserLimits { Questions = 0, Tasks = 0 })
            .AddActivityBusiness()
            .AddSessionBusiness()
            .AddQuestionBusiness()
            .AddTaskItemBusiness()
            .AddSingleton<ICurrentUser>(new TestUser(user))
            .BuildServiceProvider();
        Line($"Sizes: {questionCount} questions, {activityCount} activity entries, {taskCount} tasks.");

        await SeedQuestions(source, user, key, questionCount);
        await SeedActivity(source, user, key, activityCount);
        await database.Maintain("ANALYZE");

        using var scope = services.CreateScope();
        var questions = scope.ServiceProvider.GetRequiredService<IQuestionService>();
        var activity = scope.ServiceProvider.GetRequiredService<IActivityService>();
        var encryption = scope.ServiceProvider.GetRequiredService<IEncryptionService>();
        var none = CancellationToken.None;
        var last = Math.Max(0, questionCount - 25);

        Line("");
        Line("Questions (page of 25 unless noted)");
        await Time("list, newest first", () => questions.List(null, null, false, 0, 25, none));
        await Time("list, last page", () => questions.List(null, null, false, last, 25, none));
        await Time("list, unanswered", () => questions.List(null, null, true, 0, 25, none));
        await Time("list, updated in the last 7 days", () =>
            questions.List(
                null,
                null,
                false,
                0,
                25,
                none,
                updatedFrom: DateTimeOffset.UtcNow.AddDays(-7),
                updatedBefore: DateTimeOffset.UtcNow.AddDays(1)
            )
        );
        await Time("list, tag 'focus' (about a third of all questions)", () =>
            questions.List(null, "focus", false, 0, 25, none)
        );
        await Time("list, sort A-Z", () => questions.List(null, null, false, 0, 25, none, sort: "name"));
        await Time("list, sort unanswered first", () =>
            questions.List(null, null, false, 0, 25, none, sort: "unanswered")
        );
        await Time("search, literal text with % and _", () =>
            questions.List("100%_done", null, false, 0, 25, none)
        );
        await Time("search, common word", () => questions.List("planning", null, false, 0, 25, none));
        await Time("search, word with no match", () =>
            questions.List("zzzznomatch", null, false, 0, 25, none)
        );
        await Time("search, accent-folded 'reuniao' (translate)", () =>
            questions.List("reuniao", null, false, 0, 25, none, ignoreAccents: true)
        );
        await Time("search, accent-folded with no match", () =>
            questions.List("zzzznomatch", null, false, 0, 25, none, ignoreAccents: true)
        );
        await Time("search, word and tag 'focus'", () =>
            questions.List("planning", "focus", false, 0, 25, none)
        );

        await Time("search, common word, last page", () =>
            questions.List("planning", null, false, questionCount / 10 - 25, 25, none)
        );

        Line("");
        Line("Writes (each new question is compared with every question of the user)");
        await TimeOnce("create one question", () =>
            questions.Create(new($"Is this new {Guid.NewGuid():N}?", "Yes.", ["focus"]), "mcp", none)
        );
        QuestionBatchCreateItemDto[] batch =
        [
            .. Enumerable
                .Range(0, 100)
                .Select(index => new QuestionBatchCreateItemDto(
                    new($"Is item {index} new {Guid.NewGuid():N}?", "Yes.", ["focus"])
                )),
        ];
        var made = await TimeOnce("batch of 100 new questions", () =>
            questions.CreateBatch(batch, "mcp", none)
        );
        Assert.All(made, result => Assert.True(result.Ok));

        Line("");
        Line("Tags");
        await Time("tags, A-Z", () => questions.Tags(null, 0, 25, none));
        await Time("tags, most used", () => questions.Tags(null, 0, 25, none, sort: "count"));
        await Time("tags, search 'tag-00'", () => questions.Tags("tag-00", 0, 25, none));
        await Time("tags, last page", () => questions.Tags(null, 1_900, 25, none));

        var focus = (await questions.Tags("focus", 0, 5, none)).Items.Single(tag => tag.Tag == "focus");
        var wide = (await questions.Tags("wide", 0, 5, none)).Items.Single(tag => tag.Tag == "wide");
        Line($"Tag 'focus' links {focus.Count} questions and tag 'wide' links {wide.Count}.");

        Line("");
        Line(
            "Review, rename and delete a tag used by many questions (the log writes one entry per question)"
        );
        var focusDetails = await Time("review tag 'focus'", () => questions.GetTag(focus.Id, none));
        var logBefore = await ActivityRows(source, user);
        var rename = await TimeOnce($"rename tag 'focus' on {focus.Count} questions", () =>
            questions.UpdateTag(focus.Id, new("focus-renamed", focusDetails.Revision), "web", none)
        );
        Line(
            $"  activity entries written by the rename: {await ActivityRows(source, user) - logBefore}; result {rename}"
        );
        Line($"  peak working set so far: {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576} MiB");
        var wideDetails = await Time("review tag 'wide'", () => questions.GetTag(wide.Id, none));
        logBefore = await ActivityRows(source, user);
        var delete = await TimeOnce($"delete tag 'wide' on {wide.Count} questions", () =>
            questions.DeleteTag(wide.Id, wideDetails.Revision, "web", none)
        );
        Line(
            $"  activity entries written by the delete: {await ActivityRows(source, user) - logBefore}; result {delete}"
        );
        Line($"  peak working set so far: {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576} MiB");
        Line(
            $"  questions still readable after both changes: {(await questions.List(null, null, false, 0, 1, none)).Total}"
        );

        Line("");
        Line("Activity (page of 25)");
        await Time("activity, newest first", () => activity.List(0, 25, null, null, null, null, none));
        await Time("activity, last page", () =>
            activity.List(Math.Max(0, activityCount - 25), 25, null, null, null, null, none)
        );
        await Time("activity, status failed", () => activity.List(0, 25, "failed", null, null, null, none));
        await Time("activity, source mcp and action", () =>
            activity.List(0, 25, null, "task_update", "mcp", null, none)
        );
        await Time("activity, changes only", () =>
            activity.List(0, 25, null, null, null, null, none, changesOnly: true)
        );
        await Time("activity, search text (DayByDay-Search)", () =>
            activity.List(0, 25, null, null, null, null, none, search: "rarephrase")
        );
        await Time("activity, search text with no match", () =>
            activity.List(0, 25, null, null, null, null, none, search: "zzzznomatch")
        );
        await Time("activity, target filter", () =>
            activity.List(0, 25, null, null, null, null, none, target: "list=personal task=task42")
        );

        Line("");
        Line("Encryption");
        await Time("read the state of the key", () => encryption.Status(none));
        await TimeOnce($"new key for {questionCount} questions and {activityCount} activity entries", () =>
            encryption.ChangeKey(none)
        );
        await Time("search after the new key, common word", () =>
            questions.List("planning", null, false, 0, 25, none)
        );

        Line("");
        Line("Tasks");
        using var tasks = new PlanningHarness(source);
        var created = await SeedTasks(tasks, taskCount);
        var service = tasks.Tasks;
        await Time("tasks, search page", () => service.Search(new(Limit: 50), none));
        await Time("tasks, search open with a scheduled range", () =>
            service.Search(
                new(Status: "open", DueFrom: new(2026, 12, 1), DueTo: new(2026, 12, 31), Limit: 50),
                none
            )
        );
        await Time("tasks, search text", () => service.Search(new(Search: "invoice", Limit: 50), none));
        await Time("tasks, search accented text", () =>
            service.Search(new(Search: "reuniao", Limit: 50), none)
        );
        await Time("tasks, last page", () =>
            service.Search(new(Offset: Math.Max(0, taskCount - 50), Limit: 50), none)
        );
        try
        {
            var page = await Time("tasks, list for the web app", () => service.List(none));
            Line(
                $"  list holds {page.Tasks.Length} tasks, {System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(page).Length / 1048576.0:F1} MiB of JSON"
            );
        }
        catch (ApiErrorException error)
        {
            Line(
                $"  tasks, list for the web app: refused with {error.Message} because {taskCount} tasks exceed the list limit"
            );
        }

        tasks.Clock.Advance(TimeSpan.FromMinutes(1));
        var since = tasks.Clock.Now;
        tasks.Clock.Advance(TimeSpan.FromMinutes(1));
        var patches = created
            .Take(100)
            .Select(task => new TaskPatchItemDto(
                task.Id,
                new TaskPatchDto { Etag = task.Etag, Title = task.Title + " (edited)" }
            ))
            .ToArray();
        var results = await TimeOnce("batch of 100 task updates", () =>
            tasks.Patches.PatchBatch(patches, none)
        );
        Line($"  succeeded {results.Count(result => result.Ok)} of {results.Length}");
        var feed = await Time("change feed after the 100 updates", () => service.Changes(since, none));
        Line(
            $"  changes reported: {feed.Changes.Length}, distinct IDs {feed.Changes.Select(change => change.Id).Distinct().Count()}"
        );

        Line(
            $"Peak working set of the test process: {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576} MiB."
        );
    }

    // ---- measuring ----

    private void Line(string text) => output.WriteLine(text);

    private async Task<T> Time<T>(string label, Func<Task<T>> run)
    {
        // One warm-up run keeps connection and plan setup out of the number. The second run is reported.
        await run();
        GC.Collect();
        var allocated = GC.GetTotalAllocatedBytes(true);
        var watch = Stopwatch.StartNew();
        var result = await run();
        watch.Stop();
        var bytes = GC.GetTotalAllocatedBytes(true) - allocated;
        output.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"  {label}: {watch.Elapsed.TotalMilliseconds:F0} ms, {bytes / 1048576.0:F1} MiB allocated"
            )
        );
        return result;
    }

    // Rename and delete change data, so they run once and report that run.
    private async Task<T> TimeOnce<T>(string label, Func<Task<T>> run)
    {
        var allocated = GC.GetTotalAllocatedBytes(true);
        var watch = Stopwatch.StartNew();
        var result = await run();
        watch.Stop();
        var bytes = GC.GetTotalAllocatedBytes(true) - allocated;
        output.WriteLine(
            string.Create(
                CultureInfo.InvariantCulture,
                $"  {label}: {watch.Elapsed.TotalMilliseconds:F0} ms, {bytes / 1048576.0:F1} MiB allocated (single run)"
            )
        );
        return result;
    }

    // ---- seeding ----

    private static async Task<long> ActivityRows(NpgsqlDataSource source, Guid user)
    {
        await using var db = PlanningDatabase.SecurityContext(source);
        db.UserScope = user;
        return await db.Activity.LongCountAsync();
    }

    private static async Task SeedQuestions(NpgsqlDataSource source, Guid user, UserKey key, int count)
    {
        var random = new Random(7);
        var now = DateTimeOffset.UtcNow;
        var tagCount = 2_000;
        await using var db = PlanningDatabase.KnowledgeContext(source);
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        var tags = Enumerable
            .Range(0, tagCount)
            .Select(index => new Tag
            {
                Id = Guid.NewGuid(),
                UserId = user,
                Name = $"tag-{index:D4}",
            })
            .ToList();
        var focus = new Tag
        {
            Id = Guid.NewGuid(),
            UserId = user,
            Name = "focus",
        };
        var wide = new Tag
        {
            Id = Guid.NewGuid(),
            UserId = user,
            Name = "wide",
        };
        db.Tags.AddRange(tags);
        db.Tags.AddRange(focus, wide);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        for (var start = 0; start < count; start += 2_000)
        {
            var rows = new List<QuestionEntry>();
            var links = new List<QuestionTag>();
            for (var index = start; index < Math.Min(count, start + 2_000); index++)
            {
                var id = Guid.NewGuid();
                var updated = now.AddMinutes(-random.Next(0, 365 * 24 * 60));
                var word = Words[index % Words.Length];
                rows.Add(
                    new()
                    {
                        Id = id,
                        UserId = user,
                        Question = $"Question {index}: how should {word} be handled?",
                        Answer =
                            index % 5 == 0 ? null
                            : index % 997 == 0
                                ? $"Keep it 100%_done before {word} starts. " + new string('a', 120)
                            : $"Allow a break around {word}. " + new string('a', 160),
                        Version = 1,
                        CreatedUtc = updated,
                        UpdatedUtc = updated,
                        Source = "web",
                    }
                );
                var picked = new List<Tag>();
                if (index % 3 == 0)
                {
                    picked.Add(focus);
                }
                if (index % 10 == 1)
                {
                    picked.Add(wide);
                }
                while (picked.Count < 2)
                {
                    var tag = tags[(int)(Math.Pow(random.NextDouble(), 2) * tagCount)];
                    if (!picked.Contains(tag))
                    {
                        picked.Add(tag);
                    }
                }
                for (var position = 0; position < picked.Count; position++)
                {
                    links.Add(
                        new()
                        {
                            QuestionId = id,
                            TagId = picked[position].Id,
                            Position = position,
                        }
                    );
                }
            }
            rows.ForEach(row => key.Seal(row));
            db.Questions.AddRange(rows);
            await db.SaveChangesAsync();
            db.QuestionTags.AddRange(links);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
    }

    private static async Task SeedActivity(NpgsqlDataSource source, Guid user, UserKey key, int count)
    {
        var random = new Random(11);
        var now = DateTimeOffset.UtcNow;
        string[] actions = ["task_update", "event_create", "question_update", "task_complete", "mail_send"];
        string[] sources = ["web", "mcp", "mail"];
        await using var db = PlanningDatabase.SecurityContext(source);
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        for (var start = 0; start < count; start += 5_000)
        {
            var rows = new List<ActivityEntry>();
            for (var index = start; index < Math.Min(count, start + 5_000); index++)
            {
                var started = now.AddSeconds(-index * 30);
                rows.Add(
                    new()
                    {
                        Id = Guid.NewGuid(),
                        UserId = user,
                        Source = sources[random.Next(sources.Length)],
                        Action = actions[random.Next(actions.Length)],
                        Status = index % 50 == 0 ? "failed" : "succeeded",
                        Target = $"list=personal task=task{index % 5_000}",
                        Detail =
                            index % 2_500 == 0
                                ? "A rarephrase appears here."
                                : "Moved the dentist visit to Friday.",
                        Outcome = "1 field changed.",
                        ChangesJson =
                            index % 4 == 0
                                ? "[{\"field\":\"Title\",\"before\":\"a\",\"after\":\"b\"}]"
                                : null,
                        StartedUtc = started,
                        FinishedUtc = started.AddSeconds(1),
                    }
                );
            }
            rows.ForEach(row => key.Seal(row));
            db.Activity.AddRange(rows);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
    }

    private static async Task<TaskDto[]> SeedTasks(PlanningHarness h, int count)
    {
        var made = new List<TaskDto>();
        var day = new DateOnly(2026, 12, 21);
        var creates = Enumerable
            .Range(0, count)
            .Select(index => new TaskBatchCreateItemDto(
                new(
                    "@default",
                    $"{Words[index % Words.Length]} task {index}",
                    "Synthetic note",
                    day.AddDays(index % 60 - 20),
                    false
                )
            ))
            .ToArray();
        foreach (var chunk in creates.Chunk(100))
        {
            await h.Tasks.CreateBatch(chunk, CancellationToken.None);
        }
        var page = await h.Tasks.Search(new(Limit: 100), CancellationToken.None);
        foreach (var item in page.Tasks)
        {
            made.Add((TaskDto)item);
        }
        return made.ToArray();
    }
}
