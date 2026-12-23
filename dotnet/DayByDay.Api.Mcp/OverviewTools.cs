using System.ComponentModel;
using DayByDay.Models.Planning.Dtos.Overview;
using DayByDay.Models.Security.Constants;
using DayByDay.Planning.Business.Overview.Abstractions;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

// Read-only views across tasks, events, questions, mail and activity. Each tool returns only the areas the assistant may read.
internal sealed class OverviewTools
{
    // The areas the read scopes cover. Mail and activity need their own scopes.
    internal static string[] Allowed(string[] scopes) =>
        new[]
        {
            (McpScopes.PlanningRead, "tasks"),
            (McpScopes.PlanningRead, "events"),
            (McpScopes.KnowledgeRead, "questions"),
            (McpScopes.MailRead, "mail"),
            (McpScopes.ActivityRead, "activity"),
        }
            .Where(area => scopes.Contains(area.Item1))
            .Select(area => area.Item2)
            .ToArray();

    [McpServerTool(
        Name = "today_context",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = true,
        UseStructuredContent = true
    )]
    [Description(
        "Call this first, before you answer or act on anything about the user: late and due tasks, today's events, "
            + "open questions, unread mail and the user's own rules. "
            + "skipped names the areas you may not read, and mail.connected is false if the mailbox did not answer."
    )]
    public static Task<TodayContextDto> Today(
        IOverviewService service,
        McpInvocation call,
        [Description("IANA time zone, such as America/Toronto.")] string zone,
        CancellationToken ct,
        [Description("Default: today in zone.")] DateOnly? date = null,
        string? detail = null
    ) =>
        Run(call, "Returned today's context.", () =>
            service.Today(new(zone, date, Allowed(call.Scopes), call.Assistant), ct)
        );

    [McpServerTool(
        Name = "search_all",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = true,
        UseStructuredContent = true
    )]
    [Description(
        "Find a word or phrase in tasks, events, questions and mail at once, in any case and with or without accents. "
            + "skipped names the areas you may not read and unavailable the ones that did not answer."
    )]
    public static Task<SearchEverythingDto> Search(
        IOverviewService service,
        McpInvocation call,
        string query,
        CancellationToken ct,
        [Description("Any of tasks, events, questions and mail. Default: every area you may read.")]
            string[]? types = null,
        [Description("Results for each type.")] int limit = 10,
        [Description("IANA time zone of from. Default: UTC.")] string? zone = null,
        [Description("First of the 62 days in which events are searched. Default: today in zone.")]
            DateOnly? from = null,
        string? detail = null
    ) =>
        Run(call, "Searched the allowed areas.", () =>
            service.Search(new(query, types, Allowed(call.Scopes), limit, zone, from), ct)
        );

    [McpServerTool(
        Name = "changes_since",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = true,
        UseStructuredContent = true
    )]
    [Description(
        "Read what was created, changed, completed or deleted since the cursor of an earlier call. "
            + "A call without a cursor returns one to start from, which stays valid for 7 days."
    )]
    public static Task<ChangesDto> Changes(
        IOverviewService service,
        McpInvocation call,
        CancellationToken ct,
        string? cursor = null,
        string? detail = null
    ) => Run(call, "Returned the changes.", () => service.Changes(new(cursor, Allowed(call.Scopes)), ct));

    private static async Task<T> Run<T>(McpInvocation call, string outcome, Func<Task<T>> read)
    {
        var result = await read();
        call.Outcome = outcome;
        return result;
    }
}
