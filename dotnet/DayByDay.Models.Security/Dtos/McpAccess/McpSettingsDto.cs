using System.Text.Json.Serialization;

namespace DayByDay.Models.Security.Dtos.McpAccess;

// The user's own rules for all of their assistants, and how many days after a no they are asked again whether DayByDay is
// their central memory. Zero never asks again after a no. A yes is never asked again, whatever this says.
public sealed record McpSettingsDto(
    [property: JsonRequired] string Rules,
    [property: JsonRequired] int AskDays
);
