using System.ComponentModel;
using DayByDay.Automation.Business.Routine.Abstractions;
using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Models.Automation.Dtos.Routine;
using DayByDay.Models.Automation.Dtos.Run;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

internal sealed class AutomationTools
{
    [McpServerTool(
        Name = "routines_list",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        Idempotent = true
    )]
    [Description("Read routines, their schedule, paused state and current version.")]
    public static Task<RoutineDto[]> Routines(IRoutineService service, CancellationToken ct) =>
        service.GetAll(ct);

    [McpServerTool(
        Name = "routine_preview",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        Idempotent = true
    )]
    [Description(
        "Preview the next occurrences for a cron expression and time zone without saving a routine."
    )]
    public static Task<DateTimeOffset[]> Preview(
        IRoutineService service,
        string cron,
        string zone,
        CancellationToken ct
    ) => service.Preview(new RoutinePreviewRequestDto(cron, zone), ct);

    [McpServerTool(
        Name = "runs_list",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        Idempotent = true
    )]
    [Description("Read recent run statuses without private summaries.")]
    public static async Task<RunDto[]> Runs(IRunService service, CancellationToken ct)
    {
        var rows = await service.GetAll(ct);
        return rows.Select(row => row with { Summary = "" }).ToArray();
    }

    [McpServerTool(Name = "routine_create", ReadOnly = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Create a routine with a new UUID and version 0. Use an empty nextUtc array. Active routines schedule runs."
    )]
    public static Task<Guid> Create(
        IRoutineService service,
        RoutineCreateRequestDto routine,
        CancellationToken ct
    ) => service.Create(routine, ct);

    [McpServerTool(Name = "routine_update", ReadOnly = false, Destructive = true, OpenWorld = false)]
    [Description(
        "Replace the full routine using its ID and current version. Changing a schedule affects future runs."
    )]
    public static Task<Guid> Update(
        IRoutineService service,
        RoutineUpdateRequestDto routine,
        CancellationToken ct
    ) => service.Update(routine.Id, routine, ct);

    [McpServerTool(
        Name = "run_request",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        Idempotent = true
    )]
    [Description(
        "Request a run for a routine. Use a new run UUID and reuse it on retries. Only the owner can change tasks in Google."
    )]
    public static Task<Guid> Request(
        IRunService service,
        Guid routineId,
        Guid id,
        bool simulate,
        CancellationToken ct
    ) => service.Request(routineId, new RunRequestDto(id, simulate), ct);
}
