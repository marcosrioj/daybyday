using System.ComponentModel;
using System.Text.Json;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

internal sealed class PlanningTools
{
    public const string TodayUri = "daybyday://planning/today";

    [McpServerTool(
        Name = "today_get",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        Idempotent = true,
        UseStructuredContent = true
    )]
    [Description(
        "Return today's date and summary counts without item text. The summary covers the 200 newest items."
    )]
    public static Task<TodayDto> Today(ITaskItemService service, CancellationToken ct) => service.Today(ct);

    [McpServerResource(UriTemplate = TodayUri, MimeType = "application/json", Name = "today")]
    public static async Task<string> Read(ITaskItemService service, CancellationToken ct) =>
        JsonSerializer.Serialize(await service.Today(ct), JsonSerializerOptions.Web);

    [McpServerTool(
        Name = "items_list",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        Idempotent = true
    )]
    [Description("Read a page of planning items, newest first. Limit is 1 to 200.")]
    public static Task<TaskItemDto[]> List(
        ITaskItemService service,
        CancellationToken ct,
        int offset = 0,
        int limit = 50
    ) => service.List(offset, limit, ct);

    [McpServerTool(
        Name = "item_history",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        Idempotent = true
    )]
    [Description("Read previous revisions of a planning item by ID.")]
    public static Task<TaskItemDto[]> History(ITaskItemService service, Guid id, CancellationToken ct) =>
        service.History(id, ct);

    [McpServerTool(
        Name = "item_create",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        Idempotent = true
    )]
    [Description("Create a planning item with a new UUID and version 0. Reuse the same UUID for a retry.")]
    public static Task<Guid> Create(
        ITaskItemService service,
        TaskItemCreateRequestDto item,
        CancellationToken ct
    ) => service.Create(item, ct);

    [McpServerTool(Name = "item_update", ReadOnly = false, Destructive = true, OpenWorld = false)]
    [Description(
        "Replace a planning item using its current ID, version and full contents. Preserve fields outside the requested change."
    )]
    public static Task<Guid> Update(
        ITaskItemService service,
        TaskItemUpdateRequestDto item,
        CancellationToken ct
    ) => service.Update(item.Id, item, ct);
}
