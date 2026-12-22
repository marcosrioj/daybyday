using System.Net;
using System.Net.Http.Json;
using System.Text;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Assistant.Constants;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.GoogleTask;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mail;

internal sealed class MailClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

// The calls the synthetic Gmail received. The mailbox reads message headers several at a time, so calls arrive from more
// than one thread, and a plain List<string> sometimes lost one. Every read takes a copy under the same lock.
internal sealed class CallLog : IReadOnlyList<string>
{
    private readonly Lock gate = new();
    private readonly List<string> items = [];

    public void Add(string call)
    {
        lock (gate)
        {
            items.Add(call);
        }
    }

    public int Count
    {
        get
        {
            lock (gate)
            {
                return items.Count;
            }
        }
    }

    public string this[int index]
    {
        get
        {
            lock (gate)
            {
                return items[index];
            }
        }
    }

    public IEnumerator<string> GetEnumerator()
    {
        string[] copy;
        lock (gate)
        {
            copy = [.. items];
        }
        return ((IEnumerable<string>)copy).GetEnumerator();
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

// Synthetic Gmail. Each request is answered by path so tests can assert the exact calls.
internal sealed class GmailFake : HttpMessageHandler, IHttpClientFactory
{
    public CallLog Calls { get; } = new();
    public Dictionary<string, object> Messages { get; } = [];
    public Func<HttpRequestMessage, HttpResponseMessage>? History { get; set; }
    public Action? OnMessageRead { get; set; }
    public Func<HttpRequestMessage, HttpResponseMessage>? Other { get; set; }

    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    public static HttpResponseMessage Reply(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = JsonContent.Create(body) };

    public static object Message(
        string id,
        string from,
        string subject,
        string body,
        params string[] labels
    ) =>
        new
        {
            id,
            threadId = "thread" + id,
            labelIds = labels.Length == 0 ? ["INBOX", "UNREAD"] : labels,
            internalDate = "1797613200000",
            payload = new
            {
                mimeType = "text/plain",
                headers = new[]
                {
                    new { name = "From", value = from },
                    new { name = "To", value = "owner@example.test" },
                    new { name = "Subject", value = subject },
                },
                body = new { data = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(body)) },
            },
        };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Assert.Equal("gmail.googleapis.com", request.RequestUri!.Host);
        Assert.Equal("Bearer fixture-token", request.Headers.Authorization!.ToString());
        var absolute = request.RequestUri.AbsolutePath;
        var path = absolute.StartsWith("/upload/", StringComparison.Ordinal)
            ? "/upload" + absolute["/upload/gmail/v1/users/me".Length..]
            : absolute["/gmail/v1/users/me".Length..];
        Calls.Add($"{request.Method} {path}");
        if (path == "/history" && History != null)
        {
            return Task.FromResult(History(request));
        }
        if (path.StartsWith("/messages/", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
        {
            OnMessageRead?.Invoke();
            return Task.FromResult(
                Messages.TryGetValue(path["/messages/".Length..], out var message)
                    ? Reply(message)
                    : new HttpResponseMessage(HttpStatusCode.NotFound)
            );
        }
        return Task.FromResult(
            Other?.Invoke(request) ?? new HttpResponseMessage(HttpStatusCode.InternalServerError)
        );
    }
}

internal sealed class MailCredentials(string? email = "owner@example.test") : IGoogleMailCredentials
{
    public string? Email { get; set; } = email;

    // Gmail management is a separate permission on the consent page.
    public bool Modify { get; set; } = true;

    public string? Account() => Email;

    public bool CanModify() => Email != null && Modify;

    public ValueTask<GoogleMailAccess?> GetAccess(CancellationToken ct) =>
        ValueTask.FromResult(Email == null ? null : new GoogleMailAccess(Email, "fixture-token", Modify));
}

internal sealed class OpenAiFake : IOpenAiService
{
    public Queue<string> Outputs { get; } = new();
    public List<OpenAiPrompt> Prompts { get; } = [];
    public Exception? Failure { get; set; }
    public OpenAiStatusDto Current { get; set; } =
        new(
            OpenAiProviders.ChatGpt,
            true,
            null,
            new ChatGptStatusDto(true, true, "owner@example.test", "sample-model", "low", "idle", null, null),
            new PlatformStatusDto(false, null, null, null, null)
        );

    public Task<OpenAiStatusDto> Status(CancellationToken ct) => Task.FromResult(Current);

    public Task<string> Respond(OpenAiPrompt prompt, CancellationToken ct)
    {
        Prompts.Add(prompt);
        if (Failure != null)
        {
            return Task.FromException<string>(Failure);
        }
        return Outputs.TryDequeue(out var output)
            ? Task.FromResult(output)
            : throw new ApiErrorException("chatgpt_quota", 429);
    }

    public Task<OpenAiModelDto[]> Models(string provider, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<bool> Configure(OpenAiSettingsRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> BeginChatGpt(CancellationToken ct) => throw new NotSupportedException();

    public Task<bool> DisconnectChatGpt(CancellationToken ct) => throw new NotSupportedException();

    public Task<bool> SavePlatformKey(OpenAiKeyRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<bool> RemovePlatformKey(CancellationToken ct) => throw new NotSupportedException();

    public Task<OpenAiChoiceDto> CaptureChoice(CancellationToken ct) => throw new NotSupportedException();

    public List<OpenAiChoiceDto> Restored { get; } = [];

    public Task<bool> RestoreChoice(OpenAiChoiceDto choice, CancellationToken ct)
    {
        Restored.Add(choice);
        Current = Current with
        {
            Provider = choice.Provider,
            ChatGpt = Current.ChatGpt with { Model = choice.ChatGptModel, Effort = choice.ChatGptEffort },
            Platform = Current.Platform with { Model = choice.PlatformModel, Effort = choice.PlatformEffort },
        };
        return Task.FromResult(true);
    }
}

internal sealed class PlannerFake : IGoogleTasksService, ICalendarService
{
    public List<GoogleTaskCreateRequestDto> CreatedTasks { get; } = [];
    public List<CalendarCreateRequestDto> CreatedEvents { get; } = [];
    public ApiErrorException? EventFailure { get; set; }
    public string? CreationId { get; set; }

    public Task<string> Create(GoogleTaskCreateRequestDto request, CancellationToken ct)
    {
        CreatedTasks.Add(request);
        return Task.FromResult(CreationId ?? $"task-{CreatedTasks.Count}");
    }

    public Task<string> Create(CalendarCreateRequestDto request, CancellationToken ct)
    {
        CreatedEvents.Add(request);
        return EventFailure is { } failure ? throw failure : Task.FromResult(CreationId ?? request.Id);
    }

    public Task<GoogleTaskQueryPageDto> Search(GoogleTaskQueryDto filter, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<GoogleTaskDto> Find(string id, CancellationToken ct) => throw new NotSupportedException();

    public Task<GoogleTaskChangePageDto> Changes(DateTimeOffset sinceUtc, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<GoogleTaskBatchResultDto[]> CreateBatch(
        GoogleTaskBatchCreateItemDto[] items,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public Task<GoogleTaskBatchResultDto[]> UpdateBatch(
        GoogleTaskBatchUpdateItemDto[] items,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public Task<CalendarQueryPageDto> Search(CalendarQueryDto filter, CancellationToken ct) =>
        throw new NotSupportedException();

    Task<CalendarChangePageDto> ICalendarService.Changes(DateTimeOffset sinceUtc, CancellationToken ct) =>
        throw new NotSupportedException();

    // Mail actions read the linked task or event for its title before changing anything at Gmail.
    public Task<GoogleTaskDto> Get(string id, string listId, CancellationToken ct) =>
        Task.FromResult(
            new GoogleTaskDto(
                id,
                "etag-1",
                listId,
                "Sample task",
                "",
                null,
                false,
                false,
                null,
                null,
                null,
                null,
                null,
                []
            )
        );

    public Task<CalendarEventDto> Get(string id, CancellationToken ct) =>
        Task.FromResult(
            new CalendarEventDto(
                id,
                "etag-1",
                "Sample event",
                "",
                null,
                null,
                null,
                null,
                false,
                false,
                "",
                null,
                "default",
                "opaque",
                null,
                "default",
                [],
                null,
                null,
                null,
                0
            )
        );

    public Task<GoogleTaskPageDto> List(CancellationToken ct) => throw new NotSupportedException();

    public Task<CalendarPageDto> List(DateOnly from, DateOnly to, string zone, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<GoogleTaskOccurrencePageDto> Occurrences(DateOnly from, DateOnly to, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> Update(string id, GoogleTaskUpdateRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> Update(string id, CalendarUpdateRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> SetCompletion(
        string id,
        GoogleTaskCompletionRequestDto request,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public Task<string> SetCompletion(
        string id,
        CalendarCompletionRequestDto request,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public Task<string> CompleteDay(string id, GoogleTaskDayRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<bool> Delete(string id, string listId, string etag, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<bool> Delete(string id, string etag, CancellationToken ct) =>
        throw new NotSupportedException();
}

internal sealed record ActivityEntry(
    string Source,
    string Action,
    string Target,
    string Detail,
    string Status,
    string Outcome
);

internal sealed class ActivityFake : IActivityService
{
    public List<ActivityEntry> Entries { get; } = [];

    public Task<Guid> Start(
        string action,
        string target,
        string detail,
        CancellationToken ct,
        string source = "mcp"
    )
    {
        Entries.Add(new(source, action, target, detail, "started", ""));
        return Task.FromResult(new Guid(Entries.Count, 0, 0, new byte[8]));
    }

    public Task<bool> Finish(Guid id, string status, string target, string outcome, CancellationToken ct)
    {
        var index = BitConverter.ToInt32(id.ToByteArray(), 0) - 1;
        Entries[index] = Entries[index] with { Target = target, Status = status, Outcome = outcome };
        return Task.FromResult(true);
    }

    public Task<ActivityPageDto> List(
        int offset,
        int limit,
        string? status,
        string? action,
        string? source,
        Guid? interactionId,
        CancellationToken ct,
        bool changesOnly = false,
        bool includeChanges = false,
        string? target = null,
        string? search = null
    ) => throw new NotSupportedException();

    public Task<Guid> Append(
        ActivityAppendRequestDto request,
        Guid? mcpEntryId,
        bool viaApi,
        CancellationToken ct
    ) => throw new NotSupportedException();
}

internal sealed class ChangeLogFake : IChangeLog
{
    public List<(string Action, string Target, FieldChange[] Changes)> Records { get; } = [];

    public Task Record(string action, string target, params FieldChange[] changes)
    {
        Records.Add((action, target, changes));
        return Task.CompletedTask;
    }
}
