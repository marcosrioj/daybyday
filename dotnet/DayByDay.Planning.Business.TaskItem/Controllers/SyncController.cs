using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.TaskItem.Controllers;

[ApiController]
[Route("api/planning/sync")]
public sealed class SyncController(IPlanningSyncService service) : ControllerBase
{
    [HttpGet("status")]
    public Task<SyncStatusDto> Status(CancellationToken ct) => service.Status(ct);

    // Reports what an import would change, with counts before and after. Nothing is saved.
    [HttpGet("import-preview")]
    [ProducesResponseType<ImportReportDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status502BadGateway, "application/json")]
    public Task<ImportReportDto> Preview(CancellationToken ct) => service.Import(true, ct);

    // Copies Google Tasks and Google Calendar into the local data. The answer is the import report as JSON text.
    [HttpPost("import")]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status502BadGateway, "application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Import(CancellationToken ct) =>
        new(
            JsonSerializer.Serialize(
                await service.Import(false, ct),
                new JsonSerializerOptions(JsonSerializerDefaults.Web)
            )
        );
}
