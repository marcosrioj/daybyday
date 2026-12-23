using System.Text.Json.Serialization;

namespace DayByDay.Models.Security.Dtos.OAuth;

// Whether DayByDay is the user's central memory for one connected assistant.
public sealed record CentralMemoryRequestDto([property: JsonRequired] bool Confirmed);
