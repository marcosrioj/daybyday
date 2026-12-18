using System.Text.Json.Serialization;

namespace DayByDay.Models.Planning.Dtos.Calendar;

public sealed record CalendarCompletionRequestDto(string Etag, [property: JsonRequired] bool Completed);
