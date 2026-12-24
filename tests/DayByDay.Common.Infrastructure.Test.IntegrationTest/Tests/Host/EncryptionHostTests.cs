using System.Text.Json;
using DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// The key of a user through the real host: the sign-in that makes it, the page that shows it and the button that changes it.
[Collection("planning")]
public sealed class EncryptionHostTests(PlanningDatabase database)
{
    private const string Status = "/api/encryption";
    private const string Change = "/api/encryption/key";

    private static object Question(string text) =>
        new
        {
            question = text,
            answer = "In the drawer.",
            tags = Array.Empty<string>(),
        };

    private static async Task<(string Question, string? Answer)> Stored(BrowserHost host)
    {
        await using var db = PlanningDatabase.KnowledgeContext(host.Rows);
        var row = await db.Questions.IgnoreQueryFilters().AsNoTracking().SingleAsync();
        return (row.Question, row.Answer);
    }

    private static async Task Reads(BrowserHost host, BrowserHost.Browser user, string text)
    {
        var item = (await host.Json(user, "GET", "/api/questions")).GetProperty("items")[0];
        Assert.Equal(text, item.GetProperty("question").GetString());
        Assert.Equal("In the drawer.", item.GetProperty("answer").GetString());
    }

    [PlanningFact]
    public async Task ANewAccountIsEncryptedFromTheStartAndChangesItsKeyOnceAMonth()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("new");
        var first = await host.Json(user, "GET", Status);
        Assert.True(first.GetProperty("encrypted").GetBoolean());
        Assert.True(first.GetProperty("available").GetBoolean());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("changedUtc").ValueKind);
        Assert.Equal(JsonValueKind.Null, first.GetProperty("nextChangeUtc").ValueKind);
        // Nothing that a page gets holds a key.
        Assert.Equal(4, first.EnumerateObject().Count());
        await host.Json(user, "POST", "/api/questions", Question("Where is the spare key?"), 201);
        var stored = await Stored(host);
        Assert.DoesNotContain("spare", stored.Question);

        // The request that changes the key does not wait for itself.
        var started = DateTimeOffset.UtcNow;
        Assert.True((await host.Json(user, "POST", Change)).GetBoolean());
        Assert.InRange(DateTimeOffset.UtcNow - started, TimeSpan.Zero, TimeSpan.FromSeconds(10));
        Assert.NotEqual(stored, await Stored(host));
        await Reads(host, user, "Where is the spare key?");
        var changed = await host.Json(user, "GET", Status);
        var at = changed.GetProperty("changedUtc").GetDateTimeOffset();
        Assert.InRange(at, started.AddSeconds(-1), DateTimeOffset.UtcNow);
        Assert.Equal(at.AddMonths(1), changed.GetProperty("nextChangeUtc").GetDateTimeOffset());

        var early = await host.Json(user, "POST", Change, expected: 409);
        Assert.Equal("key_change_too_soon", early.GetProperty("errorCode").GetString());
        await Reads(host, user, "Where is the spare key?");
        // It is in the person's own log, without the key.
        var log = await host.Json(user, "GET", "/api/activity?changesOnly=true&includeChanges=true");
        Assert.Contains("encryption_key_change", log.ToString());
    }

    [PlanningFact]
    public async Task OnlyAPersonInTheirOwnBrowserReachesTheKey()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("own");
        await host.Json(null, "GET", Status, expected: 401);
        await host.Json(user with { Csrf = "" }, "POST", Change, expected: 403);
        // Another person's change leaves this one's month untouched.
        var other = await host.SignIn("other");
        await host.Json(other, "POST", Change);
        var mine = await host.Json(user, "GET", Status);
        Assert.Equal(JsonValueKind.Null, mine.GetProperty("changedUtc").ValueKind);
        await host.Json(user, "POST", Change);
    }

    // An account from before encryption has no key. What it writes is plain until its person creates one.
    [PlanningFact]
    public async Task AnEarlierAccountIsToldThatItIsNotEncryptedAndTheFirstKeyEncryptsWhatItHas()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("before");
        await using (var security = PlanningDatabase.SecurityContext(host.Rows))
        {
            await security.Users.ExecuteUpdateAsync(set =>
                set.SetProperty(row => row.EncryptionKey, (byte[]?)null)
            );
        }
        await host.Json(user, "POST", "/api/questions", Question("Where is the spare key?"), 201);
        Assert.Equal(("Where is the spare key?", "In the drawer."), await Stored(host));
        var before = await host.Json(user, "GET", Status);
        Assert.False(before.GetProperty("encrypted").GetBoolean());
        Assert.Equal(JsonValueKind.Null, before.GetProperty("nextChangeUtc").ValueKind);

        Assert.True((await host.Json(user, "POST", Change)).GetBoolean());

        var stored = await Stored(host);
        Assert.DoesNotContain("spare", stored.Question);
        Assert.DoesNotContain("drawer", stored.Answer);
        await Reads(host, user, "Where is the spare key?");
        Assert.True((await host.Json(user, "GET", Status)).GetProperty("encrypted").GetBoolean());
        // Signing in again keeps the key.
        await Reads(host, await host.SignIn("before"), "Where is the spare key?");
    }

    // As after a restore that forgot the installation key. What is not encrypted keeps working, and nothing is lost.
    [PlanningFact]
    public async Task WithoutTheInstallationKeyAPersonStillPlansTheirDay()
    {
        await using var host = await BrowserHost.Start(database);
        var user = await host.SignIn("restored");
        await host.Json(user, "POST", "/api/questions", Question("Where is the spare key?"), 201);
        byte[] key;
        await using (var security = PlanningDatabase.SecurityContext(host.Rows))
        {
            key = (await security.Users.AsNoTracking().Select(row => row.EncryptionKey).SingleAsync())!;
            // Sealed with another installation key, it does not open.
            var other = key.Reverse().ToArray();
            await security.Users.ExecuteUpdateAsync(set => set.SetProperty(row => row.EncryptionKey, other));
        }
        Assert.False((await host.Json(user, "GET", Status)).GetProperty("available").GetBoolean());
        var refused = await host.Json(user, "GET", "/api/questions", expected: 503);
        Assert.Equal("encryption_unavailable", refused.GetProperty("errorCode").GetString());

        var draft = new
        {
            listId = "@default",
            title = "Pack the van",
            description = "",
            dueDate = (string?)null,
            completed = false,
        };
        using var created = await host.Send(user, "POST", "/api/planning/tasks", draft);
        Assert.Equal(200, (int)created.StatusCode);
        // The browser says that this change is missing from the activity.
        Assert.Equal("unconfirmed", created.Headers.GetValues("DayByDay-Activity").Single());
        Assert.Contains("Pack the van", (await host.Json(user, "GET", "/api/planning/tasks")).ToString());

        await using (var security = PlanningDatabase.SecurityContext(host.Rows))
        {
            await security.Users.ExecuteUpdateAsync(set => set.SetProperty(row => row.EncryptionKey, key));
        }
        await Reads(host, user, "Where is the spare key?");
    }
}
