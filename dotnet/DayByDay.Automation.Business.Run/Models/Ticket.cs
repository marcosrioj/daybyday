using System.Text.Json.Serialization;

namespace DayByDay.Automation.Business.Run.Models;

internal sealed record Ticket(
    Guid RoutineId,
    int Version,
    string Kind,
    string Zone,
    [property: JsonPropertyName("At")] DateTimeOffset AtUtc,
    bool Simulate,
    bool Late
);
