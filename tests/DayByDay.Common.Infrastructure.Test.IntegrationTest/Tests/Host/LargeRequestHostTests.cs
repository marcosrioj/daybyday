using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// Regression: the host accepts 64 KiB in a request and these routes never raised it, so the browser could not attach a
// file of more than about 48 KB or save a long description, while MCP, which has bounds of its own, could.
[Collection("planning")]
public sealed class LargeRequestHostTests(PlanningDatabase database)
{
    private const int LongestText = 200_000;
    private const int LargestFile = 10 * 1024 * 1024;

    private static object Draft(string title, string description = "") =>
        new
        {
            listId = "@default",
            title,
            description,
            dueDate = (string?)null,
            completed = false,
        };

    [PlanningFact]
    public async Task TheBrowserAttachesAPdfOfTheLargestSizeToATask()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("reader");
        var task = (await host.Json(user, "POST", "/api/planning/tasks", Draft("Read it"))).GetString();
        var route = $"/api/planning/attachments?kind=task&ownerId={task}";
        foreach (var size in new[] { 60_000, LargestFile })
        {
            var pdf = new byte[size];
            Random.Shared.NextBytes(pdf);
            "%PDF-1.7"u8.CopyTo(pdf);
            var file = new
            {
                fileName = $"report-{size}.pdf",
                contentType = "application/pdf",
                contentBase64 = Convert.ToBase64String(pdf),
            };
            var id = (await host.Json(user, "POST", route, file)).GetString();
            var saved = await host.Json(user, "GET", "/api/planning/attachments/" + id);
            Assert.Equal(pdf, saved.GetProperty("contentBase64").GetBytesFromBase64());
        }

        // One byte more is refused for its size, with the reason.
        var refused = await host.Json(
            user,
            "POST",
            route,
            new
            {
                fileName = "larger.pdf",
                contentBase64 = Convert.ToBase64String(new byte[LargestFile + 1]),
            },
            422
        );
        Assert.Equal("invalid_attachment", refused.GetProperty("errorCode").GetString());
        Assert.Equal(2, (await host.Json(user, "GET", route)).GetArrayLength());
    }

    [PlanningFact]
    public async Task TheBrowserSavesTheLongestDescriptionOfATaskAndAnEvent()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("writer");
        // Escaped JSON takes six bytes for each of these characters, which is the most a description can need.
        var text = new string('é', LongestText);

        var task = (await host.Json(user, "POST", "/api/planning/tasks", Draft("Long", text))).GetString();
        var path = "/api/planning/tasks/" + task;
        var saved = await host.Json(user, "GET", "/api/planning/tasks/find/" + task);
        var listId = saved.GetProperty("listId").GetString();
        Assert.Equal(text, saved.GetProperty("description").GetString());
        await host.Json(
            user,
            "PUT",
            path,
            new
            {
                etag = "v1",
                listId,
                title = "Longer",
                description = text,
                dueDate = (string?)null,
                completed = false,
            }
        );
        await host.Json(user, "PATCH", path, new { etag = "v2", description = text });
        var items = Enumerable
            .Range(0, 100)
            .Select(index => new { key = "step-" + index, text = new string('é', 2000) })
            .ToArray();
        await host.Json(user, "PUT", path + "/items", items);

        var id = Guid.NewGuid().ToString("N");
        var day = new
        {
            id,
            title = "Long",
            description = text,
            zone = "UTC",
            dueDate = "2026-12-23",
        };
        await host.Json(user, "POST", "/api/planning/calendar", day);
        await host.Json(
            user,
            "PUT",
            "/api/planning/calendar/" + id,
            new
            {
                etag = "v1",
                day.id,
                title = "Longer",
                day.description,
                day.zone,
                day.dueDate,
            }
        );
        await host.Json(
            user,
            "PATCH",
            "/api/planning/calendar/" + id,
            new { etag = "v2", description = text }
        );
        var kept = await host.Json(user, "GET", "/api/planning/calendar/" + id);
        Assert.Equal(text, kept.GetProperty("description").GetString());
    }

    [PlanningFact]
    public async Task ARequestOverItsBoundSaysThatItIsTooLarge()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("sender");
        foreach (
            var (path, size) in new[]
            {
                ("/api/planning/task-lists", 70_000),
                ("/api/planning/tasks", 3_000_000),
            }
        )
        {
            var refused = await host.Json(user, "POST", path, new { title = new string('a', size) }, 413);
            Assert.Equal("request_too_large", refused.GetProperty("errorCode").GetString());
        }
    }
}
