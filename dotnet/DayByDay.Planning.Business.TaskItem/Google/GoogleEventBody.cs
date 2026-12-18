using System.Text.Json.Nodes;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Calendar;

namespace DayByDay.Planning.Business.TaskItem.Google;

internal static class GoogleEventBody
{
    public static JsonObject Create(CalendarCreateRequestDto draft)
    {
        // The UI reuses its client-generated Google ID if a create request is retried.
        if (
            !Guid.TryParseExact(draft.Id, "N", out var id)
            || id == Guid.Empty
            || id.ToString("N") != draft.Id
        )
        {
            throw Invalid();
        }

        var body = Build(
            draft.Title,
            draft.Description,
            draft.Zone,
            draft.DueDate,
            draft.EndDate,
            draft.StartUtc,
            draft.EndUtc
        );
        body["id"] = draft.Id;
        if (draft.Recurrence != "none")
        {
            if (draft.Recurrence is not ("daily" or "weekly" or "monthly"))
            {
                throw Invalid();
            }

            body["recurrence"] = new JsonArray("RRULE:FREQ=" + draft.Recurrence.ToUpperInvariant());
        }
        return body;
    }

    public static JsonObject Update(string id, CalendarUpdateRequestDto draft)
    {
        if (draft.Id != id || draft.Recurrence != "none")
        {
            throw Invalid();
        }

        return Build(
            draft.Title,
            draft.Description,
            draft.Zone,
            draft.DueDate,
            draft.EndDate,
            draft.StartUtc,
            draft.EndUtc
        );
    }

    private static JsonObject Build(
        string title,
        string description,
        string zone,
        DateOnly? day,
        DateOnly? endDate,
        DateTimeOffset? start,
        DateTimeOffset? end
    )
    {
        if (
            string.IsNullOrWhiteSpace(title)
            || title.Length > 240
            || description is not { Length: <= 10000 }
            || !TryZone(zone, out _)
        )
        {
            throw Invalid();
        }

        var body = new JsonObject { ["summary"] = title, ["description"] = description };
        if (day is { } first && first < DateOnly.MaxValue && start == null && end == null)
        {
            // Google uses an exclusive end date. Explicit nulls clear timed fields during a PATCH.
            endDate ??= first.AddDays(1);
            if (endDate <= first)
            {
                throw Invalid();
            }
            body["start"] = AllDay(first);
            body["end"] = AllDay(endDate.Value);
        }
        else if (start is { } begin && end is { } finish && begin < finish && day == null && endDate == null)
        {
            body["start"] = Timed(begin, zone);
            body["end"] = Timed(finish, zone);
        }
        else
        {
            throw Invalid();
        }

        return body;
    }

    public static bool TryZone(string zone, out TimeZoneInfo? result)
    {
        result = null;
        return zone is { Length: > 0 and <= 100 }
            && TimeZoneInfo.TryFindSystemTimeZoneById(zone, out result)
            && (result.HasIanaId || zone == "UTC");
    }

    private static JsonObject AllDay(DateOnly date) =>
        new()
        {
            ["date"] = JsonValue.Create(date),
            ["dateTime"] = null,
            ["timeZone"] = null,
        };

    private static JsonObject Timed(DateTimeOffset instant, string zone) =>
        new()
        {
            ["date"] = null,
            ["dateTime"] = instant.ToUniversalTime(),
            ["timeZone"] = zone,
        };

    private static ApiErrorException Invalid() => new("invalid_calendar_event");
}
