namespace DayByDay.Models.Security.Dtos.Activity;

public sealed record ActivityDto(
    Guid Id,
    Guid? InteractionId,
    string Source,
    string Action,
    string Status,
    string Target,
    string Detail,
    string Outcome,
    DateTimeOffset StartedUtc,
    DateTimeOffset? FinishedUtc,
    bool HasChanges = false,
    ActivityChangeDto[]? Changes = null,
    string? Agent = null
);
