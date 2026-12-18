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
            || !TryZone(draft.Zone, out var zone)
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
            draft.EndUtc,
            new(
                draft.Location,
                draft.Visibility,
                draft.Transparency,
                draft.ColorId,
                draft.ReminderMode,
                draft.Reminders
            )
        );
        body["id"] = draft.Id;
        if (GoogleRecurrence.Rule(draft, zone!) is { } rule)
        {
            body["recurrence"] = new JsonArray(rule);
        }
        return body;
    }

    public static JsonObject Update(string id, CalendarUpdateRequestDto draft)
    {
        if (draft.Id != id || draft.Recurrence != "none" || !TryZone(draft.Zone, out _))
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
            draft.EndUtc,
            new(
                draft.Location,
                draft.Visibility,
                draft.Transparency,
                draft.ColorId,
                draft.ReminderMode,
                draft.Reminders
            )
        );
    }

    internal static void ProtectExistingSettings(
        JsonObject body,
        CalendarUpdateRequestDto draft,
        GoogleEvent current
    )
    {
        if (current.RecurringEventId != null && draft.Visibility != null)
        {
            // A more restrictive visibility on one occurrence applies to the entire series at Google.
            if (draft.Visibility != (current.Visibility ?? "default"))
            {
                throw new ApiErrorException("google_calendar_forbidden");
            }
            body.Remove("visibility");
        }

        // A travel event can have different start and end zones. Leave both intact on a detail-only edit.
        if (
            draft.StartUtc != null
            && draft.StartUtc == current.Start?.DateTime
            && draft.EndUtc == current.End?.DateTime
            && (current.Start?.TimeZone == null || current.Start.TimeZone == draft.Zone)
        )
        {
            body.Remove("start");
            body.Remove("end");
        }
    }

    private static JsonObject Build(
        string title,
        string description,
        string zone,
        DateOnly? day,
        DateOnly? endDate,
        DateTimeOffset? start,
        DateTimeOffset? end,
        GoogleEventSettings settings
    )
    {
        if (string.IsNullOrWhiteSpace(title) || title.Length > 240 || description is not { Length: <= 10000 })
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

        settings.Apply(body);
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
