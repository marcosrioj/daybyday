using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.Authorization;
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

    // Copies the connected account's tasks and calendar into the local data. The answer is the import report as JSON text.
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

    // One run of the sync engine: pull what changed at the connected providers, then push the local edits they have not
    // seen. The answer is the run report as JSON text.
    [HttpPost("run")]
    [Produces("application/json")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status502BadGateway, "application/json")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<JsonResult> Run(CancellationToken ct) =>
        new(
            JsonSerializer.Serialize(
                await service.Run(false, ct),
                new JsonSerializerOptions(JsonSerializerDefaults.Web)
            )
        );

    // Records that need a choice: changed on both sides, refused by the provider when created there, or a task list
    // deleted here that still holds tasks there. Each carries both versions.
    [HttpGet("conflicts")]
    public Task<SyncConflictPageDto> Conflicts(CancellationToken ct) => service.Conflicts(ct);

    // keep=mine pushes this app's version over the provider's, creates the record again when the provider has none, or
    // deletes a task list there with the tasks it still holds. keep=theirs takes the provider's version, deletes the
    // record here when the provider has none, or brings a deleted task list back. kind is task, event or task_list.
    [HttpPost("conflicts/{kind}/{id}")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status404NotFound, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public Task<bool> Resolve(string kind, string id, [FromQuery] string keep, CancellationToken ct) =>
        service.Resolve(kind, id, keep, ct);

    // Reached only through the private connector. The service checks the channel ID and its secret token.
    [AllowAnonymous]
    [HttpPost("notify")]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status401Unauthorized, "application/json")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<bool> Notify(CancellationToken ct)
    {
        var headers = Request.Headers;
        if (
            !Guid.TryParse(headers["X-Goog-Channel-ID"].ToString(), out var channel)
            || !await service.Notify(
                channel,
                headers["X-Goog-Channel-Token"].ToString(),
                headers["X-Goog-Resource-State"].ToString(),
                ct
            )
        )
        {
            throw new ApiErrorException("invalid_sync_channel", 401);
        }
        return true;
    }
}
