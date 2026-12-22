using System.ComponentModel;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

internal sealed class ActivityTools
{
    [McpServerTool(
        Name = "activity_list",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Read the logged calls and what came of them, newest first. "
            + "interactionId shows one call with the details added to it."
    )]
    public static async Task<ActivityPageDto> List(
        IActivityService service,
        McpInvocation call,
        CancellationToken ct,
        int offset = 0,
        int limit = 50,
        [Description("started, succeeded, failed or cancelled.")] string? status = null,
        [Description("A tool name.")] string? action = null,
        [Description("mcp, web or mail.")] string? source = null,
        Guid? interactionId = null,
        string? detail = null
    )
    {
        var page = await service.List(offset, limit, status, action, source, interactionId, ct);
        call.Outcome = $"Returned {page.Items.Length} activity records.";
        return page;
    }

    [McpServerTool(
        Name = "activity_append",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        UseStructuredContent = true
    )]
    [Description(
        "Add a decision, a correction or a checked result to an earlier call, which itself stays as it is."
    )]
    public static Task<Guid> Append(
        IActivityService service,
        McpInvocation call,
        [Description("The ID of the call itself, not of a detail added to it.")] Guid interactionId,
        string detail,
        CancellationToken ct
    )
    {
        call.Outcome = "Detail added.";
        return service.Append(new ActivityAppendRequestDto(interactionId, detail), call.Id, ct);
    }
}
