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
    public static async Task<RoutineDto[]> Routines(
        IRoutineService service,
        McpInvocation call,
        CancellationToken ct,
        [Description(McpInvocation.DetailHint)] string? detail = null
    )
    {
        var routines = await service.GetAll(ct);
        call.Outcome = $"Returned {routines.Length} routines.";
        return routines;
    }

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
    public static async Task<DateTimeOffset[]> Preview(
        IRoutineService service,
        McpInvocation call,
        string cron,
        string zone,
        CancellationToken ct,
        [Description(McpInvocation.DetailHint)] string? detail = null
    )
    {
        var dates = await service.Preview(new RoutinePreviewRequestDto(cron, zone), ct);
        call.Outcome = $"Previewed {dates.Length} scheduled times.";
        return dates;
    }

    [McpServerTool(
        Name = "runs_list",
        ReadOnly = true,
        Destructive = false,
        OpenWorld = false,
        Idempotent = true
    )]
    [Description("Read recent run statuses without private summaries.")]
    public static async Task<RunDto[]> Runs(
        IRunService service,
        McpInvocation call,
        CancellationToken ct,
        [Description(McpInvocation.DetailHint)] string? detail = null
    )
    {
        var rows = await service.GetAll(ct);
        call.Outcome = $"Returned {rows.Length} run statuses.";
        return rows.Select(row => row with { Summary = "" }).ToArray();
    }

    [McpServerTool(Name = "routine_create", ReadOnly = false, Destructive = false, OpenWorld = false)]
    [Description(
        "Create a routine with a new UUID and version 0. Use an empty nextUtc array. Active routines schedule runs."
    )]
    public static Task<Guid> Create(
        IRoutineService service,
        McpInvocation call,
        RoutineCreateRequestDto routine,
        [Description(McpInvocation.DetailHint)] string detail,
        CancellationToken ct
    )
    {
        call.Outcome = routine.Paused ? "Paused routine created." : "Active routine created.";
        return service.Create(routine, ct);
    }

    [McpServerTool(Name = "routine_update", ReadOnly = false, Destructive = true, OpenWorld = false)]
    [Description(
        "Replace the full routine using its ID and current version. Changing a schedule affects future runs."
    )]
    public static Task<Guid> Update(
        IRoutineService service,
        McpInvocation call,
        RoutineUpdateRequestDto routine,
        [Description(McpInvocation.DetailHint)] string detail,
        CancellationToken ct
    )
    {
        call.Outcome = routine.Paused ? "Routine saved as paused." : "Routine saved as active.";
        return service.Update(routine.Id, routine, ct);
    }

    [McpServerTool(
        Name = "run_request",
        ReadOnly = false,
        Destructive = false,
        OpenWorld = false,
        Idempotent = true
    )]
    [Description(
        "Request a run for a routine. Use a new run UUID and reuse it on retries. Real runs read Google Tasks and never change them."
    )]
    public static Task<Guid> Request(
        IRunService service,
        McpInvocation call,
        Guid routineId,
        Guid id,
        bool simulate,
        [Description(McpInvocation.DetailHint)] string detail,
        CancellationToken ct
    )
    {
        call.Outcome = simulate ? "Simulation request accepted." : "Live run request accepted.";
        return service.Request(routineId, new RunRequestDto(id, simulate), ct);
    }
}
