using System.Text.Json.Serialization;

namespace DayByDay.Models.Planning.Dtos.TaskItem;

public sealed record TaskCompletionRequestDto(
    string Etag,
    string ListId,
    [property: JsonRequired] DateOnly? DueDate,
    [property: JsonRequired] bool Completed
);
