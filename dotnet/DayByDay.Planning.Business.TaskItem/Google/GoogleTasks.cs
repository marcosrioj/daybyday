using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Planning.Business.TaskItem.Google;

internal sealed class GoogleTasks(HttpClient client, IGoogleCalendarCredentials credentials)
{
    private const string Root = "https://tasks.googleapis.com/tasks/v1";
    private const string Fields = "id,etag,title,notes,due,status,deleted,assignmentInfo";
    private const int MaxLists = 100;
    private const int MaxTasks = 5000;
    private const int MaxPages = 50;

    private sealed record Page<T>(T[]? Items, string? NextPageToken);

    private sealed record Receipt(string Id);

    private sealed record Entry(
        string Id,
        string Etag,
        string? Title,
        string? Notes,
        DateTimeOffset? Due,
        string? Status,
        bool Deleted,
        JsonElement? AssignmentInfo
    )
    {
        public bool ReadOnly => AssignmentInfo is not null;
        public DateOnly? DueDate => Due is { } due ? DateOnly.FromDateTime(due.Date) : null;

        public GoogleTaskDto ToTask(string listId)
        {
            if (
                !ValidId(Id)
                || string.IsNullOrWhiteSpace(Etag)
                || Status is not ("needsAction" or "completed")
            )
            {
                throw Unavailable();
            }
            return new(Id, Etag, listId, Title ?? "", Notes ?? "", DueDate, Status == "completed", ReadOnly);
        }
    }

    public async Task<GoogleTaskPageDto> List(CancellationToken ct)
    {
        var token = await credentials.GetAccessToken(ct);
        if (token == null)
        {
            return new(false, [], []);
        }

        var lists = new List<GoogleTaskListDto>();
        var tasks = new List<GoogleTaskDto>();
        const string url = Root + "/users/@me/lists?maxResults=1000&fields=nextPageToken,items(id,title)";
        await foreach (var list in Items<GoogleTaskListDto>(url, token, ct))
        {
            if (lists.Count >= MaxLists)
            {
                throw Limit();
            }
            if (!ValidId(list.Id) || list.Title == null)
            {
                throw Unavailable();
            }
            lists.Add(list);
            var records =
                Collection(list.Id)
                + "?maxResults=100&showCompleted=true&showHidden=true&showAssigned=true&showDeleted=false"
                + $"&fields=nextPageToken,items({Fields})";
            await foreach (var item in Items<Entry>(records, token, ct))
            {
                if (item.Deleted)
                {
                    continue;
                }
                if (tasks.Count >= MaxTasks)
                {
                    throw Limit();
                }
                tasks.Add(item.ToTask(list.Id));
            }
        }
        return new(true, lists.ToArray(), tasks.ToArray());
    }

    private async IAsyncEnumerable<T> Items<T>(
        string initial,
        string token,
        [EnumeratorCancellation] CancellationToken ct
    )
    {
        var url = initial;
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < MaxPages; index++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await Send(request, token, ct);
            var page = await Read<Page<T>>(response, ct);
            foreach (var item in page.Items ?? [])
            {
                ct.ThrowIfCancellationRequested();
                yield return item ?? throw Unavailable();
            }
            if (string.IsNullOrEmpty(page.NextPageToken))
            {
                yield break;
            }
            if (!tokens.Add(page.NextPageToken))
            {
                throw Unavailable();
            }
            url = QueryHelpers.AddQueryString(initial, "pageToken", page.NextPageToken);
        }
        throw Limit();
    }

    public async Task<string> Create(GoogleTaskCreateRequestDto draft, CancellationToken ct)
    {
        var body = Body(draft.Title, draft.Description, draft.Completed);
        using var request = new HttpRequestMessage(HttpMethod.Post, Collection(draft.ListId) + "?fields=id")
        {
            Content = WithDueDate(body, draft.DueDate, null),
        };
        // Google assigns the ID. A lost response must be reconciled by reading the list.
        using var response = await Send(request, await RequireToken(ct), ct);
        var receipt = await Read<Receipt>(response, ct);
        return ValidId(receipt.Id) ? receipt.Id : throw Unavailable();
    }

    public async Task<string> Update(string id, GoogleTaskUpdateRequestDto draft, CancellationToken ct)
    {
        var resource = Resource(draft.ListId, id);
        var body = Body(draft.Title, draft.Description, draft.Completed);
        var tag = StrongTag(draft.Etag);
        var token = await RequireToken(ct);
        var current = await RequireEditable(resource, id, tag, token, ct);
        using var request = new HttpRequestMessage(HttpMethod.Patch, resource + "?fields=id")
        {
            Content = WithDueDate(body, draft.DueDate, current.DueDate),
        };
        request.Headers.IfMatch.Add(tag);
        using var response = await Send(request, token, ct);
        var receipt = await Read<Receipt>(response, ct);
        return receipt.Id == id ? id : throw Unavailable();
    }

    public async Task<bool> Delete(string id, string listId, string etag, CancellationToken ct)
    {
        var resource = Resource(listId, id);
        var tag = StrongTag(etag);
        var token = await RequireToken(ct);
        await RequireEditable(resource, id, tag, token, ct);
        using var request = new HttpRequestMessage(HttpMethod.Delete, resource);
        request.Headers.IfMatch.Add(tag);
        using var response = await Send(request, token, ct);
        return true;
    }

    private async Task<Entry> RequireEditable(
        string resource,
        string id,
        EntityTagHeaderValue tag,
        string token,
        CancellationToken ct
    )
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            resource + "?fields=id,etag,due,deleted,assignmentInfo"
        );
        using var response = await Send(request, token, ct);
        var current = await Read<Entry>(response, ct);
        if (current.Deleted || current.Id != id || !StrongTag(current.Etag).Equals(tag))
        {
            throw ApiErrorException.Conflict;
        }
        // Removing an assigned task also deletes the original in Docs or Chat.
        if (current.ReadOnly)
        {
            throw new ApiErrorException("google_task_read_only");
        }
        return current;
    }

    private static bool ValidId(string id) =>
        id is { Length: > 0 and <= 512 }
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or ':' or '=');

    private static string Collection(string listId) =>
        ValidId(listId) || listId == "@default" ? $"{Root}/lists/{listId}/tasks" : throw Invalid();

    private static string Resource(string listId, string id) =>
        ValidId(id) ? $"{Collection(listId)}/{id}" : throw Invalid();

    private static EntityTagHeaderValue StrongTag(string etag)
    {
        if (etag is not { Length: > 0 and <= 512 })
        {
            throw Invalid();
        }
        if (etag.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '/' or '+' or '='))
        {
            etag = $"\"{etag}\"";
        }
        if (!EntityTagHeaderValue.TryParse(etag, out var tag) || tag.IsWeak || tag.Tag is "*" or "\"\"")
        {
            throw Invalid();
        }
        return tag;
    }

    private static Dictionary<string, string?> Body(string title, string description, bool completed)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Length > 1024 || description is not { Length: <= 8192 })
        {
            throw Invalid();
        }
        return new()
        {
            ["title"] = title,
            ["notes"] = description,
            ["status"] = completed ? "completed" : "needsAction",
        };
    }

    private static JsonContent WithDueDate(Dictionary<string, string?> body, DateOnly? due, DateOnly? current)
    {
        // Rewriting the same date can erase a time set in Google Tasks. Null removes an existing date.
        if (due != current)
        {
            body["due"] = due?.ToString("yyyy-MM-dd'T00:00:00Z'", CultureInfo.InvariantCulture);
        }
        return JsonContent.Create(body);
    }

    private async Task<string> RequireToken(CancellationToken ct) =>
        await credentials.GetAccessToken(ct) ?? throw new ApiErrorException("google_tasks_disconnected");

    private async Task<HttpResponseMessage> Send(
        HttpRequestMessage request,
        string token,
        CancellationToken ct
    )
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            var response = await client.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                return response;
            }
            response.Dispose();
            throw response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => new ApiErrorException("google_reconnect", 503),
                HttpStatusCode.Forbidden => new ApiErrorException("google_tasks_denied"),
                HttpStatusCode.TooManyRequests => new ApiErrorException("google_tasks_busy", 503),
                HttpStatusCode.BadRequest => Invalid(),
                HttpStatusCode.NotFound or HttpStatusCode.Gone => new ApiErrorException(
                    "google_task_missing",
                    404
                ),
                HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict => ApiErrorException.Conflict,
                _ => Unavailable(),
            };
        }
        catch (HttpRequestException)
        {
            throw Unavailable();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw Unavailable();
        }
    }

    private static async Task<T> Read<T>(HttpResponseMessage response, CancellationToken ct)
        where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw Unavailable();
        }
        catch (JsonException)
        {
            throw Unavailable();
        }
    }

    private static ApiErrorException Invalid() => new("invalid_google_task");

    private static ApiErrorException Limit() => new("google_tasks_limit");

    private static ApiErrorException Unavailable() => new("google_tasks_unavailable", 502);
}
