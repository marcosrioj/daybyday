using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Models.Planning.Dtos.Overview;
using DayByDay.Planning.Business.Overview.Abstractions;
using DayByDay.Planning.Business.Overview.BusinessRules;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DayByDay.Planning.Business.Overview.Controllers;

// The views across every kind of record, for the signed-in person. They leave email out: only an assistant with an email
// permission reads the mailbox itself.
[ApiController]
[Route("api/overview")]
public sealed class OverviewController(IOverviewService service) : ControllerBase
{
    private static readonly string[] Records =
    [
        OverviewTypes.Tasks,
        OverviewTypes.Events,
        OverviewTypes.Questions,
    ];

    // Tasks that are due or late, today's events and unanswered questions.
    [HttpGet("today")]
    [ProducesResponseType<TodayContextDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    public Task<TodayContextDto> Today(
        [FromQuery] string zone,
        [FromQuery] DateOnly? date,
        CancellationToken ct
    ) => service.Today(new(zone, date, Records), ct);

    // Finds a word or phrase in tasks, events and questions at once.
    [HttpGet("search")]
    [ProducesResponseType<SearchEverythingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    public Task<SearchEverythingDto> Search(
        [FromQuery] string query,
        [FromQuery] string[]? types,
        [FromQuery] string? zone,
        [FromQuery] DateOnly? from,
        [FromQuery] int limit = 10,
        CancellationToken ct = default
    ) => service.Search(new(query, types, Records, limit, zone, from), ct);

    // What was created, changed, completed or deleted since the cursor of an earlier answer.
    [HttpGet("changes")]
    [ProducesResponseType<ChangesDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResult>(StatusCodes.Status422UnprocessableEntity, "application/json")]
    public Task<ChangesDto> Changes([FromQuery] string? cursor, CancellationToken ct) =>
        service.Changes(new(cursor, [.. Records, OverviewTypes.Activity]), ct);
}
