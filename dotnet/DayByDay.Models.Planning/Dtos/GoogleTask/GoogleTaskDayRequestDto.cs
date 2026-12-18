using System.Text.Json.Serialization;

namespace DayByDay.Models.Planning.Dtos.GoogleTask;

public sealed record GoogleTaskDayRequestDto(
    string Etag,
    string ListId,
    [property: JsonRequired] DateOnly DueDate,
    [property: JsonRequired] DateOnly NextDate
);
