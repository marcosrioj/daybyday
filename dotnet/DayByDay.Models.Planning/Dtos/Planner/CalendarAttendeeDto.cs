namespace DayByDay.Models.Planning.Dtos.Planner;

// Response is needsAction, accepted, declined or tentative. An event keeps at most 200 attendees.
public sealed record CalendarAttendeeDto(
    string Email,
    string? Name = null,
    string Response = "needsAction",
    bool Optional = false
);
