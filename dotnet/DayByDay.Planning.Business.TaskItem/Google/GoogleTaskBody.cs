using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleTask;

namespace DayByDay.Planning.Business.TaskItem.Google;

internal sealed class GoogleTaskBody
{
    private readonly JsonObject _body;

    public const int MaxTitle = 1024;
    public const int MaxDescription = 8192;

    private GoogleTaskBody(
        string title,
        string description,
        bool completed,
        DateOnly? deadline,
        bool clearDeadline
    )
    {
        // Say which limit failed, with the numbers, so a client can shorten the text instead of guessing.
        if (description is { Length: > MaxDescription })
        {
            throw new ApiErrorException("description_too_long")
            {
                Details = new Dictionary<string, object?>
                {
                    ["field"] = "description",
                    ["limit"] = MaxDescription,
                    ["actual"] = description.Length,
                },
            };
        }
        if (
            string.IsNullOrWhiteSpace(title)
            || title.Length > MaxTitle
            || description is null
            || (deadline != null && clearDeadline)
        )
        {
            throw new ApiErrorException("invalid_google_task");
        }

        _body = new()
        {
            ["title"] = title,
            ["notes"] = description,
            ["status"] = completed ? "completed" : "needsAction",
        };
        if (deadline is { } day)
        {
            _body["deadline"] = new JsonObject
            {
                ["date"] = new JsonObject
                {
                    ["year"] = day.Year,
                    ["month"] = day.Month,
                    ["day"] = day.Day,
                },
            };
        }
        else if (clearDeadline)
        {
            // Google distinguishes an explicit empty deadline object from an omitted deadline.
            _body["deadline"] = new JsonObject();
        }
    }

    internal static JsonContent Create(GoogleTaskCreateRequestDto draft) =>
        new GoogleTaskBody(
            draft.Title,
            draft.Description,
            draft.Completed,
            draft.Deadline,
            false
        ).WithDueDate(draft.DueDate, null);

    internal static GoogleTaskBody Update(GoogleTaskUpdateRequestDto draft) =>
        new(draft.Title, draft.Description, draft.Completed, draft.Deadline, draft.ClearDeadline);

    internal void OmitUnchanged(string? title, string? notes, string? status)
    {
        if (_body["title"]?.GetValue<string>() == title)
        {
            _body.Remove("title");
        }
        if (_body["notes"]?.GetValue<string>() == (notes ?? ""))
        {
            _body.Remove("notes");
        }
        if (_body["status"]?.GetValue<string>() == status)
        {
            _body.Remove("status");
        }
    }

    internal JsonContent WithDueDate(DateOnly? due, DateOnly? current)
    {
        // Rewriting the same date can erase a time set in Google Tasks. Null removes an existing date.
        if (due != current)
        {
            _body["due"] = due?.ToString("yyyy-MM-dd'T00:00:00Z'", CultureInfo.InvariantCulture);
        }
        return JsonContent.Create(_body);
    }
}
