using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// What an assistant can do with several records at once, and its views across them, over the HTTP routes of the browser.
// Each route acts for the signed-in user only.
[Collection("planning")]
public sealed class SharedRouteHostTests(PlanningDatabase database)
{
    private static object Draft(string title, string? due = null, string? recurrence = null) =>
        new
        {
            listId = "@default",
            title,
            description = "",
            dueDate = due,
            completed = false,
            recurrence,
        };

    // Sends a batch and checks which of its items succeeded. The response names the operation to undo.
    private static async Task<(JsonElement Results, string Operation)> Batch(
        BrowserHost host,
        BrowserHost.Browser user,
        string method,
        string path,
        object body,
        params bool[] expected
    )
    {
        using var response = await host.Send(user, method, path, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var results = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expected, results.EnumerateArray().Select(item => item.GetProperty("ok").GetBoolean()));
        return (results, Assert.Single(response.Headers.GetValues("DayByDay-Operation")));
    }

    // Changes one record and answers the operation that takes the change back.
    private static async Task<string> Change(
        BrowserHost host,
        BrowserHost.Browser user,
        string method,
        string path,
        object body
    )
    {
        using var response = await host.Send(user, method, path, body);
        Assert.True(response.IsSuccessStatusCode);
        return Assert.Single(response.Headers.GetValues("DayByDay-Operation"));
    }

    // Undoes one operation and answers how many records it brought back.
    private static async Task<int> Undo(
        BrowserHost host,
        BrowserHost.Browser user,
        string kind,
        string operation
    )
    {
        var undone = await host.Json(
            user,
            "POST",
            $"/api/planning/history/undo?kind={kind}&operation={operation}"
        );
        return undone.GetProperty("restored").GetArrayLength();
    }

    private static string[] Texts(JsonElement list, string name) =>
        list.EnumerateArray().Select(item => item.GetProperty(name).GetString()!).ToArray();

    // How many records changed in each step of one record's history. An undo of the step takes all of them back.
    private static async Task<int[]> ChangedTogether(
        BrowserHost host,
        BrowserHost.Browser user,
        string kind,
        string id
    )
    {
        var history = await host.Json(user, "GET", $"/api/planning/history?kind={kind}&recordId={id}");
        return history
            .GetProperty("versions")
            .EnumerateArray()
            .Select(step => step.GetProperty("records").GetInt32())
            .ToArray();
    }

    [PlanningFact]
    public async Task TasksAreCreatedEditedAndDeletedTogetherAndUndoneAsOne()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("planner");
        var other = await host.SignIn("neighbour");
        const string batch = "/api/planning/tasks/batch";

        // One bad item fails alone and keeps its place.
        var (created, _) = await Batch(
            host,
            user,
            "POST",
            batch,
            new[]
            {
                new { task = Draft("First") },
                new { task = Draft(" ") },
                new { task = Draft("Second") },
            },
            true,
            false,
            true
        );
        var ids = new[] { created[0], created[2] }
            .Select(item => item.GetProperty("id").GetString()!)
            .ToArray();
        var first = await host.Json(user, "GET", "/api/planning/tasks/find/" + ids[0]);
        var listId = first.GetProperty("listId").GetString();

        // Another user's edit of the same tasks finds nothing.
        var edit = ids.Select(id => new { id, task = new { etag = "v1", priority = 3 } }).ToArray();
        await Batch(host, other, "PATCH", batch, edit, false, false);
        var (_, edited) = await Batch(host, user, "PATCH", batch, edit, true, true);
        Assert.Equal(
            3,
            (await host.Json(user, "GET", "/api/planning/tasks/find/" + ids[1]))
                .GetProperty("priority")
                .GetInt32()
        );

        // One undo takes the whole edit back, for its user only, and leaves what happened since alone.
        var third = await host.Json(user, "POST", "/api/planning/tasks", Draft("Third"));
        await host.Json(
            other,
            "POST",
            "/api/planning/history/undo?kind=task&operation=" + edited,
            expected: 404
        );
        Assert.Equal(2, await Undo(host, user, "task", edited));
        await host.Json(user, "GET", "/api/planning/tasks/find/" + third.GetString());
        var restored = await host.Json(user, "GET", "/api/planning/tasks/find/" + ids[1]);
        Assert.NotEqual(3, restored.GetProperty("priority").GetInt32());

        var etag = restored.GetProperty("etag").GetString();
        var delete = ids.Select(id => new
        {
            id,
            listId,
            etag,
        });
        await Batch(host, other, "POST", batch + "/delete", delete, false, false);
        var (_, deleted) = await Batch(host, user, "POST", batch + "/delete", delete, true, true);
        await host.Json(user, "GET", "/api/planning/tasks/find/" + ids[0], expected: 404);
        Assert.Equal(2, await Undo(host, user, "task", deleted));
        await host.Json(user, "GET", "/api/planning/tasks/find/" + ids[0]);

        var empty = await host.Json(user, "POST", batch, Array.Empty<object>(), 422);
        Assert.Equal("invalid_batch", empty.GetProperty("errorCode").GetString());
    }

    [PlanningFact]
    public async Task TasksCompletedTogetherAreCompletionsInTheirHistoryAndActivity()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("planner");
        var ids = new List<string>();
        foreach (var title in new[] { "Sweep", "Mop" })
        {
            ids.Add((await host.Json(user, "POST", "/api/planning/tasks", Draft(title))).GetString()!);
        }
        Task Complete(bool completed, string etag) =>
            Batch(
                host,
                user,
                "PATCH",
                "/api/planning/tasks/batch",
                ids.Select(id => new { id, task = new { etag, completed } }),
                true,
                true
            );
        await Complete(true, "v1");
        await Complete(false, "v2");

        var history = await host.Json(user, "GET", "/api/planning/history?kind=task&recordId=" + ids[0]);
        Assert.Equal(["reopen", "complete", "create"], Texts(history.GetProperty("versions"), "operation"));
        var together = await ChangedTogether(host, user, "task", ids[0]);
        Assert.Equal([2, 2, 1], together);
        var activity = await host.Json(user, "GET", "/api/activity?action=task_completion");
        Assert.Equal(4, activity.GetProperty("total").GetInt32());

        // With another field in the same edit it is an ordinary one.
        await Batch(
            host,
            user,
            "PATCH",
            "/api/planning/tasks/batch",
            new[]
            {
                new
                {
                    id = ids[0],
                    task = new
                    {
                        etag = "v3",
                        completed = true,
                        priority = 1,
                    },
                },
            },
            true
        );
        history = await host.Json(user, "GET", "/api/planning/history?kind=task&recordId=" + ids[0]);
        Assert.Equal("update", history.GetProperty("versions")[0].GetProperty("operation").GetString());
    }

    // Completing a repeating task also opens its next date. Writing the earlier state again would leave both open, so the
    // change is taken back by its operation.
    [PlanningFact]
    public async Task AWriteOfOneRecordNamesTheOperationThatTakesItBack()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("planner");
        const string tasks = "/api/planning/tasks";
        async Task<(string? Date, bool Done)[]> Dates() =>
            (await host.Json(user, "GET", tasks))
                .GetProperty("tasks")
                .EnumerateArray()
                .Select(task =>
                    (task.GetProperty("dueDate").GetString(), task.GetProperty("completed").GetBoolean())
                )
                .Order()
                .ToArray();
        var id = (
            await host.Json(user, "POST", tasks, Draft("Water the plants", "2026-12-21", "FREQ=WEEKLY"))
        ).GetString();
        async Task<string> Complete(bool completed)
        {
            var task = await host.Json(user, "GET", $"{tasks}/find/{id}");
            var body = new
            {
                etag = task.GetProperty("etag").GetString(),
                listId = task.GetProperty("listId").GetString(),
                dueDate = task.GetProperty("dueDate").GetString(),
                completed,
            };
            return await Change(host, user, "PUT", $"{tasks}/{id}/completion", body);
        }

        var completed = await Complete(true);
        (string?, bool)[] both = [("2026-12-21", true), ("2026-12-28", false)];
        Assert.Equal(both, await Dates());
        Assert.Equal(2, await Undo(host, user, "task", completed));
        Assert.Equal([("2026-12-21", false)], await Dates());

        // The undo of a reopening completes the task again and opens no other date.
        await Complete(true);
        Assert.Equal(1, await Undo(host, user, "task", await Complete(false)));
        Assert.Equal(both, await Dates());

        var draft = new
        {
            id = Guid.NewGuid().ToString("N"),
            title = "Dentist",
            description = "",
            zone = "UTC",
            dueDate = "2026-12-23",
        };
        var added = await Change(host, user, "POST", "/api/planning/calendar", draft);
        Assert.Equal(1, await Undo(host, user, "event", added));
        await host.Json(user, "GET", "/api/planning/calendar/" + draft.id, expected: 404);

        var question = new
        {
            question = "Which dentist?",
            answer = "Dr. Silva",
            tags = new[] { "home" },
        };
        var asked = await Change(host, user, "POST", "/api/questions", question);
        Assert.Equal(1, await Undo(host, user, "question", asked));
        Assert.Empty((await host.Json(user, "GET", "/api/questions")).GetProperty("items").EnumerateArray());
    }

    [PlanningFact]
    public async Task EventsAreDeletedTogetherAndRepeatingTasksArePaged()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("planner");
        var other = await host.SignIn("neighbour");
        var ids = new List<string>();
        foreach (var title in new[] { "Breakfast", "Lunch" })
        {
            var id = Guid.NewGuid().ToString("N");
            var item = new
            {
                id,
                title,
                description = "",
                zone = "UTC",
                dueDate = "2026-12-23",
            };
            ids.Add((await host.Json(user, "POST", "/api/planning/calendar", item)).GetString()!);
        }
        var delete = ids.Select(id => new { id, etag = "v1" }).ToArray();
        const string route = "/api/planning/calendar/batch/delete";
        await Batch(host, other, "POST", route, delete, false, false);
        var (_, deleted) = await Batch(host, user, "POST", route, delete, true, true);
        await host.Json(user, "GET", "/api/planning/calendar/" + ids[0], expected: 404);
        Assert.Equal(2, await Undo(host, user, "event", deleted));
        await host.Json(user, "GET", "/api/planning/calendar/" + ids[0]);

        await host.Json(
            user,
            "POST",
            "/api/planning/tasks",
            Draft("Water the plants", "2026-12-01", "FREQ=DAILY")
        );
        const string range = "/api/planning/tasks/occurrences?from=2026-12-01&to=2026-12-08";
        var all = await host.Json(user, "GET", range);
        Assert.False(all.GetProperty("hasMore").GetBoolean());
        var dates = Texts(all.GetProperty("occurrences"), "scheduledDate");
        var page = await host.Json(user, "GET", range + "&offset=2&limit=3");
        Assert.True(page.GetProperty("hasMore").GetBoolean());
        Assert.Equal(dates[2..5], Texts(page.GetProperty("occurrences"), "scheduledDate"));
        Assert.Empty(Texts((await host.Json(other, "GET", range)).GetProperty("occurrences"), "title"));
        await host.Json(user, "GET", range + "&limit=0", expected: 422);
    }

    [PlanningFact]
    public async Task QuestionsAreCreatedAndEditedTogetherAndPatchedInPart()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("reader");
        var other = await host.SignIn("neighbour");
        static object Entry(string question, string? answer, int? version = null) =>
            version is { } number
                ? new
                {
                    question,
                    answer,
                    tags = new[] { "home" },
                    version = number,
                }
                : new
                {
                    question,
                    answer,
                    tags = new[] { "home" },
                };

        const string batch = "/api/questions/batch";
        var (created, _) = await Batch(
            host,
            user,
            "POST",
            batch,
            new[]
            {
                new { entry = Entry("Which bank?", null) },
                new { entry = Entry("Which doctor?", "Dr. Silva") },
            },
            true,
            true
        );
        var ids = Texts(created, "id");
        var update = ids.Select(id => new { id, entry = Entry("Which one is it?", "The first", 1) })
            .ToArray();
        await Batch(host, other, "PUT", batch, update, false, false);
        var (_, edited) = await Batch(host, user, "PUT", batch, update, true, true);

        // A field that is left out stays, and a stale version is refused.
        var path = "/api/questions/" + ids[1];
        await host.Json(other, "PATCH", path, new { version = 2, answerAppend = "Mine" }, 404);
        Assert.True(
            (await host.Json(user, "PATCH", path, new { version = 2, answerAppend = "And why" })).GetBoolean()
        );
        await host.Json(user, "PATCH", path, new { version = 2, answer = "Late" }, 409);
        var saved = await host.Json(user, "GET", path);
        Assert.Equal("Which one is it?", saved.GetProperty("question").GetString());
        Assert.StartsWith("The first", saved.GetProperty("answer").GetString());
        Assert.EndsWith("And why", saved.GetProperty("answer").GetString());
        Assert.Equal("home", saved.GetProperty("tags")[0].GetString());
        Assert.Equal("web", saved.GetProperty("source").GetString());
        Assert.Equal(3, saved.GetProperty("version").GetInt32());

        // A batch is undone whole or not at all, so one question that changed since keeps all of it.
        var together = await ChangedTogether(host, user, "question", ids[1]);
        Assert.Equal([1, 2, 2], together);
        var undo = "/api/planning/history/undo?kind=question&operation=" + edited;
        var stale = await host.Json(user, "POST", undo, expected: 409);
        Assert.Equal("revision_conflict", stale.GetProperty("errorCode").GetString());
        await host.Json(user, "POST", "/api/planning/history/undo?kind=question&recordId=" + ids[1]);
        Assert.Equal(2, await Undo(host, user, "question", edited));
        saved = await host.Json(user, "GET", path);
        Assert.Equal("Which doctor?", saved.GetProperty("question").GetString());
        Assert.Equal("Dr. Silva", saved.GetProperty("answer").GetString());
    }

    [PlanningFact]
    public async Task TheOverviewCoversTheRecordsOfItsUserAndLeavesMailOut()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("planner");
        var other = await host.SignIn("neighbour");
        const string changes = "/api/overview/changes";
        var start = await host.Json(user, "GET", changes);
        Assert.True(start.GetProperty("initial").GetBoolean());
        Assert.Equal("email", Assert.Single(start.GetProperty("skipped").EnumerateArray()).GetString());
        var cursor = "?cursor=" + start.GetProperty("cursor").GetString();

        var done = await host.Json(user, "POST", "/api/planning/tasks", Draft("Find the old passport"));
        await Batch(
            host,
            user,
            "PATCH",
            "/api/planning/tasks/batch",
            new[] { new { id = done.GetString(), task = new { etag = "v1", completed = true } } },
            true
        );
        await host.Json(user, "POST", "/api/planning/tasks", Draft("Renew the passport", "2026-12-23"));
        await host.Json(user, "POST", "/api/planning/tasks", Draft("Call about the passport", "2026-12-20"));
        await host.Json(
            user,
            "POST",
            "/api/planning/calendar",
            new
            {
                id = Guid.NewGuid().ToString("N"),
                title = "Passport office",
                description = "",
                zone = "UTC",
                dueDate = "2026-12-23",
            }
        );
        await host.Json(
            user,
            "POST",
            "/api/questions",
            new
            {
                question = "Where is my passport?",
                answer = (string?)null,
                tags = Array.Empty<string>(),
            },
            201
        );

        const string today = "/api/overview/today?zone=UTC&date=2026-12-23";
        var day = await host.Json(user, "GET", today);
        Assert.Equal(["Renew the passport"], Texts(day.GetProperty("todayTasks"), "title"));
        Assert.Equal(["Call about the passport"], Texts(day.GetProperty("overdueTasks"), "title"));
        Assert.Equal(["Passport office"], Texts(day.GetProperty("events"), "title"));
        Assert.Equal(1, day.GetProperty("questions").GetProperty("total").GetInt32());
        Assert.Equal(JsonValueKind.Null, day.GetProperty("email").ValueKind);
        Assert.Equal("email", Assert.Single(day.GetProperty("skipped").EnumerateArray()).GetString());

        const string search = "/api/overview/search?query=PASSPORT&from=2026-12-01";
        var found = await host.Json(user, "GET", search);
        // The completed task was made first and still comes after the work to do.
        Assert.Equal(
            ["Renew the passport", "Call about the passport", "Find the old passport"],
            Texts(found.GetProperty("tasks"), "title")
        );
        Assert.Single(found.GetProperty("events").EnumerateArray());
        Assert.Single(found.GetProperty("questions").EnumerateArray());
        Assert.Empty(found.GetProperty("email").EnumerateArray());
        var only = await host.Json(user, "GET", search + "&types=questions&types=email");
        Assert.Empty(only.GetProperty("tasks").EnumerateArray());
        Assert.Single(only.GetProperty("questions").EnumerateArray());
        Assert.Equal("email", Assert.Single(only.GetProperty("skipped").EnumerateArray()).GetString());

        var since = await host.Json(user, "GET", changes + cursor);
        var kinds = since
            .GetProperty("changes")
            .EnumerateArray()
            .Select(item => item.GetProperty("type").GetString() + " " + item.GetProperty("kind").GetString())
            .Where(kind => !kind.StartsWith("activity ", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);
        // A task that a batch completed is one completion, not an edit as well.
        Assert.Equal(
            ["events created", "questions created", "tasks completed", "tasks created", "tasks created"],
            kinds
        );

        // Another user sees none of it, and a wrong value says which one.
        Assert.Empty(Texts((await host.Json(other, "GET", today)).GetProperty("todayTasks"), "title"));
        Assert.Empty((await host.Json(other, "GET", search)).GetProperty("tasks").EnumerateArray());
        Assert.Empty(
            (await host.Json(other, "GET", changes + cursor)).GetProperty("changes").EnumerateArray()
        );
        await host.Json(user, "GET", "/api/overview/today?zone=Nowhere", expected: 422);
        await host.Json(user, "GET", "/api/overview/search?query=a&types=files", expected: 422);
        await host.Json(user, "GET", changes + "?cursor=unknown", expected: 422);
    }

    // A request names any number of tasks and events, also none of one kind or none at all.
    [PlanningFact]
    public async Task TheTitlesOfSeveralRecordsAreReadAtOnce()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("planner");
        var other = await host.SignIn("neighbour");
        const string records = "/api/planning/records";
        var task = (
            await host.Json(user, "POST", "/api/planning/tasks", Draft("Renew the passport", "2026-12-23"))
        ).GetString();
        var visit = (
            await host.Json(
                user,
                "POST",
                "/api/planning/calendar",
                new
                {
                    id = Guid.NewGuid().ToString("N"),
                    title = "Passport office",
                    description = "",
                    zone = "UTC",
                    dueDate = "2026-12-24",
                }
            )
        ).GetString();
        Assert.Empty((await host.Json(user, "GET", records)).EnumerateArray());
        Assert.Equal(["Renew the passport"], await Titles(user, $"?task={task}"));
        Assert.Equal(["Passport office"], await Titles(user, $"?event={visit}&event=gone"));
        Assert.Equal(
            ["Renew the passport", "Passport office"],
            await Titles(user, $"?task={task}&task={Guid.NewGuid()}&event={visit}")
        );
        Assert.Empty(await Titles(other, $"?task={task}&event={visit}"));
        await host.Json(null, "GET", records, expected: 401);

        async Task<string[]> Titles(BrowserHost.Browser browser, string query) =>
            Texts(await host.Json(browser, "GET", records + query), "title");
    }

    [PlanningFact]
    public async Task ARouteNeedsASessionAndAWriteNeedsItsToken()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("planner");
        foreach (var path in new[] { "today?zone=UTC", "search?query=a", "changes" })
        {
            await host.Json(null, "GET", "/api/overview/" + path, expected: 401);
        }
        var writes = new[]
        {
            ("POST", "/api/planning/tasks/batch"),
            ("PATCH", "/api/planning/tasks/batch"),
            ("POST", "/api/planning/tasks/batch/delete"),
            ("POST", "/api/planning/calendar/batch/delete"),
            ("POST", "/api/questions/batch"),
            ("PUT", "/api/questions/batch"),
            ("PATCH", "/api/questions/" + Guid.NewGuid()),
        };
        foreach (var (method, path) in writes)
        {
            await host.Json(null, method, path, Array.Empty<object>(), 401);
            await host.Json(user with { Csrf = "wrong" }, method, path, Array.Empty<object>(), 403);
        }
    }
}
