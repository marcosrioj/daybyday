using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Planning.Business.TaskItem.Google;

internal sealed class GoogleTasks(
    HttpClient client,
    IGoogleCalendarCredentials credentials,
    IChangeLog? log = null
)
{
    private const string Root = "https://tasks.googleapis.com/tasks/v1";
    private const string Fields =
        "id,etag,title,notes,due,status,deleted,assignmentInfo,parent,deadline/date,webViewLink,updated,completed,links";
    private const int MaxLists = 100;
    private const int MaxTasks = 50_000;
    private const int MaxPages = 500;

    private sealed record Page<T>(T[]? Items, string? NextPageToken);

    private sealed record Receipt(string Id, string? Etag = null);

    private sealed record ChangeEntry(
        string Id,
        string? Title,
        string? Status,
        bool Deleted,
        DateTimeOffset? Updated,
        DateTimeOffset? Completed
    );

    private sealed record DayReceipt(string Id, string Status, DateTimeOffset? Due);

    private sealed record DeadlineInfo(CalendarDate? Date);

    private sealed record CalendarDate(int Year, int Month, int Day)
    {
        // Google also supports partial date structures. Never invent a month, year or day.
        public DateOnly? CompleteDate() =>
            Year is >= 1 and <= 9999
            && Month is >= 1 and <= 12
            && Day >= 1
            && Day <= DateTime.DaysInMonth(Year, Month)
                ? new DateOnly(Year, Month, Day)
                : null;
    }

    private sealed record RelatedLink(string? Type, string? Description, string? Link);

    private sealed record Entry(
        string Id,
        string Etag,
        string? Title,
        string? Notes,
        DateTimeOffset? Due,
        string? Status,
        bool Deleted,
        JsonElement? AssignmentInfo,
        string? Parent,
        DeadlineInfo? Deadline,
        string? WebViewLink,
        DateTimeOffset? Updated,
        DateTimeOffset? Completed,
        RelatedLink[]? Links
    )
    {
        public bool ReadOnly => AssignmentInfo is not null;
        public DateOnly? DueDate => Due is { } due ? DateOnly.FromDateTime(due.Date) : null;

        public FieldChange CompletionChange(bool? completed) =>
            new(
                "Status",
                Status switch
                {
                    "completed" => "Completed",
                    "needsAction" => "Open",
                    _ => null,
                },
                GoogleChanges.Status(completed)
            );

        public FieldChange[] Changes(GoogleTaskUpdateRequestDto? edit)
        {
            var deadline = Deadline?.Date?.CompleteDate();
            var after = edit == null || edit.ClearDeadline ? null : edit.Deadline ?? deadline;
            return
            [
                new("Title", GoogleChanges.Text(Title), GoogleChanges.Text(edit?.Title)),
                new("Description", GoogleChanges.Text(Notes), GoogleChanges.Text(edit?.Description)),
                new("Scheduled date", GoogleChanges.Date(DueDate), GoogleChanges.Date(edit?.DueDate)),
                new("Deadline", GoogleChanges.Date(deadline), GoogleChanges.Date(after)),
                new("Parent task", Parent, edit == null ? null : Parent),
                CompletionChange(edit?.Completed),
            ];
        }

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
            var links = new List<GoogleTaskLinkDto>();
            foreach (var item in Links ?? [])
            {
                if (GoogleLink.Https(item.Link) is { } url)
                {
                    links.Add(new(item.Type ?? "generic", item.Description ?? "", url.AbsoluteUri));
                }
            }
            return new(
                Id,
                Etag,
                listId,
                Title ?? "",
                Notes ?? "",
                DueDate,
                Status == "completed",
                ReadOnly,
                Parent,
                Deadline?.Date?.CompleteDate(),
                GoogleLink.ToTask(WebViewLink),
                Updated?.ToUniversalTime(),
                Completed?.ToUniversalTime(),
                links.ToArray()
            );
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
            await AppendTasks(list.Id, token, tasks, ct);
        }
        return new(true, lists.ToArray(), tasks.ToArray());
    }

    private async Task AppendTasks(
        string listId,
        string token,
        List<GoogleTaskDto> tasks,
        CancellationToken ct
    )
    {
        var records =
            Collection(listId)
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
            tasks.Add(item.ToTask(listId));
        }
    }

    internal async Task<(GoogleTaskDto Current, List<GoogleTaskDto> Tasks)> ReadDayList(
        string id,
        GoogleTaskDayRequestDto draft,
        CancellationToken ct
    )
    {
        if (
            !ValidId(id)
            || !ValidId(draft.ListId)
            || draft.DueDate == default
            || draft.NextDate <= draft.DueDate
        )
        {
            throw Invalid();
        }
        var tag = StrongTag(draft.Etag);
        var tasks = new List<GoogleTaskDto>();
        await AppendTasks(draft.ListId, await RequireToken(ct), tasks, ct);
        if (
            tasks.Where(t => t.Id == id).ToArray() is not [var current]
            || !StrongTag(current.Etag).Equals(tag)
            || current.DueDate != draft.DueDate
            || current.Completed
        )
        {
            throw ApiErrorException.Conflict;
        }
        if (current.ReadOnly || current.ParentId != null || current.Deadline != null)
        {
            throw new ApiErrorException("google_task_read_only");
        }
        return (current, tasks);
    }

    public async Task<GoogleTaskDto> Get(string id, string listId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            Resource(listId, id) + "?fields=" + Fields
        );
        using var response = await Send(request, await RequireToken(ct), ct);
        var item = await Read<Entry>(response, ct);
        if (item.Id != id)
        {
            throw Unavailable();
        }
        if (item.Deleted)
        {
            throw new ApiErrorException("google_task_missing", 404);
        }
        return item.ToTask(listId);
    }

    // Google filters by update time on its side, so only changed tasks (including deleted ones) travel.
    public async Task<GoogleTaskChangePageDto> Changes(DateTimeOffset since, CancellationToken ct)
    {
        var token = await credentials.GetAccessToken(ct);
        if (token == null)
        {
            return new(false, []);
        }
        var changes = new List<GoogleTaskChangeDto>();
        var count = 0;
        const string lists = Root + "/users/@me/lists?maxResults=1000&fields=nextPageToken,items(id,title)";
        var min = since.UtcDateTime.ToString(
            "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
            System.Globalization.CultureInfo.InvariantCulture
        );
        await foreach (var list in Items<GoogleTaskListDto>(lists, token, ct))
        {
            if (++count > MaxLists)
            {
                throw Limit();
            }
            if (!ValidId(list.Id))
            {
                throw Unavailable();
            }
            var url =
                Collection(list.Id)
                + "?maxResults=100&showCompleted=true&showHidden=true&showAssigned=true&showDeleted=true"
                + $"&updatedMin={Uri.EscapeDataString(min)}"
                + "&fields=nextPageToken,items(id,title,status,deleted,updated,completed)";
            await foreach (var item in Items<ChangeEntry>(url, token, ct))
            {
                if (!ValidId(item.Id) || item.Updated is not { } updated)
                {
                    throw Unavailable();
                }
                if (changes.Count >= MaxTasks)
                {
                    throw Limit();
                }
                changes.Add(
                    new(
                        item.Id,
                        list.Id,
                        item.Title ?? "",
                        item.Status == "completed",
                        item.Deleted,
                        updated.ToUniversalTime(),
                        item.Completed?.ToUniversalTime()
                    )
                );
            }
        }
        return new(true, changes.ToArray());
    }

    // The Tasks API reads a task only inside its list, so ask each list until one has the ID.
    public async Task<GoogleTaskDto> Find(string id, CancellationToken ct)
    {
        // An ID that cannot be a Google task ID names no task.
        if (!ValidId(id))
        {
            throw new ApiErrorException("google_task_missing", 404);
        }
        var token = await RequireToken(ct);
        var lists = new List<GoogleTaskListDto>();
        const string url = Root + "/users/@me/lists?maxResults=1000&fields=nextPageToken,items(id,title)";
        await foreach (var list in Items<GoogleTaskListDto>(url, token, ct))
        {
            if (lists.Count >= MaxLists || !ValidId(list.Id))
            {
                throw lists.Count >= MaxLists ? Limit() : Unavailable();
            }
            lists.Add(list);
        }
        foreach (var list in lists)
        {
            try
            {
                return await Get(id, list.Id, ct);
            }
            catch (ApiErrorException error)
                when (error.Message is "google_task_missing" or "invalid_google_task")
            {
                // Google answers 404, or 400 for an ID another list does not know. Try the next list.
            }
        }
        throw new ApiErrorException("google_task_missing", 404);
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
        var url = Collection(draft.ListId) + "?fields=id";
        if (draft.ParentId is { } parent)
        {
            if (!ValidId(parent))
            {
                throw Invalid();
            }
            url = QueryHelpers.AddQueryString(url, "parent", parent);
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = GoogleTaskBody.Create(draft),
        };
        // Google assigns the ID. A lost response must be reconciled by reading the list.
        using var response = await Send(request, await RequireToken(ct), ct);
        var receipt = await Read<Receipt>(response, ct);
        if (!ValidId(receipt.Id))
        {
            throw Unavailable();
        }
        if (log != null)
        {
            await log.Record("task_create", $"list={draft.ListId} task={receipt.Id}");
        }
        return receipt.Id;
    }

    public async Task<string> Update(string id, GoogleTaskUpdateRequestDto draft, CancellationToken ct) =>
        (await Edit(id, draft, false, ct)).Id;

    // The same edit, answering with the etag Google assigned so a batch can chain later edits.
    public async Task<string> UpdateEtag(string id, GoogleTaskUpdateRequestDto draft, CancellationToken ct) =>
        (await Edit(id, draft, true, ct)).Etag ?? throw Unavailable();

    private async Task<Receipt> Edit(
        string id,
        GoogleTaskUpdateRequestDto draft,
        bool etag,
        CancellationToken ct
    )
    {
        var resource = Resource(draft.ListId, id);
        var body = GoogleTaskBody.Update(draft);
        var tag = StrongTag(draft.Etag);
        var token = await RequireToken(ct);
        var current = await RequireEditable(resource, id, tag, token, ct);
        body.OmitUnchanged(current.Title, current.Notes, current.Status);
        var saved = await Patch(
            resource,
            id,
            tag,
            token,
            body.WithDueDate(draft.DueDate, current.DueDate),
            ct,
            withEtag: etag
        );
        if (log != null)
        {
            await log.Record("task_update", $"list={draft.ListId} task={id}", current.Changes(draft));
        }
        return saved;
    }

    public async Task<string> SetCompletion(
        string id,
        GoogleTaskCompletionRequestDto draft,
        CancellationToken ct,
        GoogleTaskDto? completeDay = null
    )
    {
        var resource = Resource(draft.ListId, id);
        var tag = StrongTag(draft.Etag);
        var token = await RequireToken(ct);
        var current = await RequireEditable(resource, id, tag, token, ct);
        if (
            current.DueDate != draft.DueDate
            || completeDay != null
                && (
                    !draft.Completed
                    || current.Status != "needsAction"
                    || current.Parent != null
                    || current.Deadline != null
                    || current.Title != completeDay.Title
                    || GoogleLink.ToTask(current.WebViewLink) != completeDay.WebLink
                )
        )
        {
            throw ApiErrorException.Conflict;
        }
        var body = JsonContent.Create(new { status = draft.Completed ? "completed" : "needsAction" });
        ct.ThrowIfCancellationRequested();
        var saved = (await Patch(resource, id, tag, token, body, ct, completeDay)).Id;
        if (log != null)
        {
            await log.Record(
                completeDay != null ? "task_complete_day" : "task_completion",
                $"list={draft.ListId} task={id}",
                current.CompletionChange(draft.Completed)
            );
        }
        return saved;
    }

    private async Task<Receipt> Patch(
        string resource,
        string id,
        EntityTagHeaderValue tag,
        string token,
        JsonContent body,
        CancellationToken ct,
        GoogleTaskDto? day = null,
        bool withEtag = false
    )
    {
        var fields =
            day != null ? "id,status,due"
            : withEtag ? "id,etag"
            : "id";
        using var request = new HttpRequestMessage(HttpMethod.Patch, resource + "?fields=" + fields)
        {
            Content = body,
        };
        request.Headers.IfMatch.Add(tag);
        if (day == null)
        {
            using var response = await Send(request, token, ct);
            var receipt = await Read<Receipt>(response, ct);
            return receipt.Id == id && (!withEtag || !string.IsNullOrWhiteSpace(receipt.Etag))
                ? receipt
                : throw Unavailable();
        }

        try
        {
            using var response = await Send(request, token, ct);
            var receipt = await Read<DayReceipt>(response, ct);
            if (
                receipt.Id == day.Id
                && receipt.Status == "completed"
                && receipt.Due is { } due
                && DateOnly.FromDateTime(due.Date) == day.DueDate
            )
            {
                return new(day.Id);
            }
        }
        catch (ApiErrorException error) when (error.Message == "invalid_google_task")
        {
            throw new ApiErrorException("google_task_day_rejected");
        }
        catch (Exception error) when (error is ApiErrorException { Status: 502 } or IOException)
        {
            // The PATCH may have succeeded. Never repeat it or assume a future task proves completion.
        }

        return await ReconcileDay(day, tag, ct);
    }

    private async Task<Receipt> ReconcileDay(
        GoogleTaskDto day,
        EntityTagHeaderValue tag,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        GoogleTaskDto original;
        EntityTagHeaderValue version;
        try
        {
            original = await Get(day.Id, day.ListId, ct);
            version = StrongTag(original.Etag);
        }
        catch (Exception error) when (error is ApiErrorException or IOException)
        {
            throw DayUnconfirmed();
        }
        if (original.DueDate != day.DueDate || original.WebLink != day.WebLink || original.Title != day.Title)
        {
            throw DayUnconfirmed();
        }
        if (!original.Completed)
        {
            throw new ApiErrorException("google_task_day_open", 409);
        }
        return !version.Equals(tag) ? new(day.Id) : throw DayUnconfirmed();
    }

    // Renames a task list. Google keeps no etag precondition for a list title, so the last write wins.
    public async Task RenameList(string listId, string title, CancellationToken ct)
    {
        if (!ValidId(listId))
        {
            throw Invalid();
        }
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            $"{Root}/users/@me/lists/{listId}?fields=id"
        )
        {
            Content = JsonContent.Create(new { title }),
        };
        using var response = await Send(request, await RequireToken(ct), ct);
    }

    // Creates a task list and answers the ID Google assigned. A lost answer is reconciled by the next read, which
    // matches an unlinked list by its title before a second one is created.
    public async Task<string> CreateList(string title, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Length > GoogleTaskBody.MaxTitle)
        {
            throw Invalid();
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Root}/users/@me/lists?fields=id")
        {
            Content = JsonContent.Create(new { title }),
        };
        using var response = await Send(request, await RequireToken(ct), ct);
        var receipt = await Read<Receipt>(response, ct);
        return ValidId(receipt.Id) ? receipt.Id : throw Unavailable();
    }

    // Deletes a task list. Google deletes every task in it too, so the sync engine asks CountTasks first.
    public async Task DeleteList(string listId, CancellationToken ct)
    {
        if (!ValidId(listId))
        {
            throw Invalid();
        }
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{Root}/users/@me/lists/{listId}");
        using var response = await Send(request, await RequireToken(ct), ct);
    }

    // How many tasks the list holds now. Completed, hidden and assigned tasks count, deleted ones do not.
    public async Task<int> CountTasks(string listId, CancellationToken ct)
    {
        if (!ValidId(listId))
        {
            throw Invalid();
        }
        var count = 0;
        var url =
            Collection(listId)
            + "?maxResults=100&showCompleted=true&showHidden=true&showAssigned=true&showDeleted=false"
            + "&fields=nextPageToken,items(id,deleted)";
        await foreach (var item in Items<Entry>(url, await RequireToken(ct), ct))
        {
            count += item.Deleted ? 0 : 1;
        }
        return count;
    }

    public async Task<bool> Delete(string id, string listId, string etag, CancellationToken ct)
    {
        var resource = Resource(listId, id);
        var tag = StrongTag(etag);
        var token = await RequireToken(ct);
        var current = await RequireEditable(resource, id, tag, token, ct);
        using var request = new HttpRequestMessage(HttpMethod.Delete, resource);
        request.Headers.IfMatch.Add(tag);
        using var response = await Send(request, token, ct);
        if (log != null)
        {
            await log.Record("task_delete", $"list={listId} task={id}", current.Changes(null));
        }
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
            resource
                + "?fields=id,etag,due,title,notes,status,deleted,assignmentInfo,parent,deadline/date,webViewLink"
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
                HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => Invalid(),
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

    private static ApiErrorException DayUnconfirmed() => new("google_task_day_unconfirmed", 502);

    private static ApiErrorException Limit() => new("google_tasks_limit");

    private static ApiErrorException Unavailable() => new("google_tasks_unavailable", 502);
}
