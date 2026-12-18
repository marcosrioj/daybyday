using System.Text.Json.Serialization;

namespace DayByDay.Models.Planning.Dtos.GoogleTask;

public sealed record GoogleTaskCompletionRequestDto(
    string Etag,
    string ListId,
    [property: JsonRequired] DateOnly? DueDate,
    [property: JsonRequired] bool Completed
);
