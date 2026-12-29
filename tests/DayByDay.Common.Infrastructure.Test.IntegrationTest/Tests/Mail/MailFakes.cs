using System.Net;
using System.Net.Http.Json;
using System.Text;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using DayByDay.Models.Planning.Dtos.Calendar;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Models.Planning.Dtos.TaskItem;
using DayByDay.Models.Security.Dtos.Activity;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Common.Domain;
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
    ) => InThread("thread" + id, id, from, subject, body, labels);

    public static object InThread(
        string threadId,
        string id,
        string from,
        string subject,
        string body,
        params string[] labels
    ) =>
        new
        {
            id,
            threadId,
            labelIds = labels.Length == 0 ? ["INBOX", "UNREAD"] : labels,
            internalDate = "1797613200000",
            payload = new
            {
                mimeType = "text/plain",
                headers = new[]
                {
                    new { name = "From", value = from },
                    new { name = "To", value = "user@example.test" },
                    new { name = "Subject", value = subject },
                },
                body = new { data = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(body)) },
            },
        };

    // An inbox message whose only body has the given type.
    public static object Body(string id, string from, string subject, string mimeType, string body) =>
        new
        {
            id,
            threadId = "thread" + id,
            labelIds = new[] { "INBOX", "UNREAD" },
            internalDate = "1797613200000",
            payload = new
            {
                mimeType,
                headers = new[]
                {
                    new { name = "From", value = from },
                    new { name = "To", value = "user@example.test" },
                    new { name = "Subject", value = subject },
                },
                body = new { data = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(body)) },
            },
        };

    // An inbox message with headers of its own, such as the ones that a system adds to mail it sends by itself.
    public static object WithHeaders(
        string id,
        string from,
        string subject,
        string body,
        params (string Name, string Value)[] headers
    ) =>
        new
        {
            id,
            threadId = "thread" + id,
            labelIds = new[] { "INBOX", "UNREAD" },
            internalDate = "1797613200000",
            payload = new
            {
                mimeType = "text/plain",
                headers = headers
                    .Prepend(("Subject", subject))
                    .Prepend(("To", "user@example.test"))
                    .Prepend(("From", from))
                    .Select(header => new { name = header.Item1, value = header.Item2 })
                    .ToArray(),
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

// The connected mailbox of one user, or none.
internal sealed class MailCredentials(string? email = "user@example.test") : IMailCredentials
{
    public string? Email { get; set; } = email;

    // Managing mail is a separate permission on the consent page.
    public bool Modify { get; set; } = true;

    public MailAccount? Account(string provider) =>
        provider == GoogleMail.ProviderId && Email != null ? new(Email, Modify) : null;

    public ValueTask<string?> GetAccessToken(string provider, CancellationToken ct) =>
        ValueTask.FromResult(Account(provider) == null ? null : "fixture-token");
}

// What an admin set for Gmail notifications. Nothing is set unless a test does.
internal sealed class PushSettings
{
    public Dictionary<string, string> Values { get; } = [];

    public GooglePush At(string? hostname) =>
        new(new EnvironmentVariables(name => Values.GetValueOrDefault(name)), hostname);
}

internal sealed class OpenAiFake : IOpenAiService
{
    public Queue<string> Outputs { get; } = new();
    public List<OpenAiPrompt> Prompts { get; } = [];
    public Exception? Failure { get; set; }
    public OpenAiStatusDto Current { get; set; } =
        new(new(true, null, "sample-model", "low"), new(true, null, "sample-model", "low"));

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
            : throw new ApiErrorException("openai_quota", 429);
    }
}

internal sealed class PlannerFake : ITasksService, ICalendarService
{
    public List<TaskCreateRequestDto> CreatedTasks { get; } = [];
    public List<CalendarCreateRequestDto> CreatedEvents { get; } = [];
    public ApiErrorException? EventFailure { get; set; }
    public string? CreationId { get; set; }

    public Task<string> Create(TaskCreateRequestDto request, CancellationToken ct)
    {
        CreatedTasks.Add(request);
        return Task.FromResult(CreationId ?? $"task-{CreatedTasks.Count}");
    }

    public Task<string> Create(CalendarCreateRequestDto request, CancellationToken ct)
    {
        CreatedEvents.Add(request);
        return EventFailure is { } failure ? throw failure : Task.FromResult(CreationId ?? request.Id);
    }

    // Sorting looks for a record it would repeat. This planner holds none. MailDuplicateTests use the real one.
    public Task<TaskQueryPageDto> Search(TaskQueryDto filter, CancellationToken ct) =>
        Task.FromResult(new TaskQueryPageDto([], [], false));

    public Task<TaskDto> Find(string id, CancellationToken ct) => throw new NotSupportedException();

    public Task<TaskChangePageDto> Changes(DateTimeOffset sinceUtc, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<TaskBatchResultDto[]> CreateBatch(TaskBatchCreateItemDto[] items, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<CalendarQueryPageDto> Search(CalendarQueryDto filter, CancellationToken ct) =>
        Task.FromResult(new CalendarQueryPageDto([], false));

    Task<CalendarChangePageDto> ICalendarService.Changes(DateTimeOffset sinceUtc, CancellationToken ct) =>
        throw new NotSupportedException();

    // Mail actions read the linked task or event for its title before changing anything at Gmail.
    public Task<TaskDto> Get(string id, string listId, CancellationToken ct) =>
        Task.FromResult(
            new TaskDto(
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

    public Task<TaskPageDto> List(CancellationToken ct) => throw new NotSupportedException();

    public Task<CalendarPageDto> List(DateOnly from, DateOnly to, string zone, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<TaskOccurrencePageDto> Occurrences(
        DateOnly from,
        DateOnly to,
        int offset,
        int? limit,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public Task<string> Update(string id, TaskUpdateRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> Update(string id, CalendarUpdateRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> SetCompletion(string id, TaskCompletionRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> SetCompletion(
        string id,
        CalendarCompletionRequestDto request,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public Task<TaskBatchResultDto[]> DeleteBatch(TaskBatchDeleteItemDto[] items, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<CalendarBatchResultDto[]> DeleteBatch(
        CalendarBatchDeleteItemDto[] items,
        CancellationToken ct
    ) => throw new NotSupportedException();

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

    public Task<Guid> Append(ActivityAppendRequestDto request, Guid? mcpEntryId, CancellationToken ct) =>
        throw new NotSupportedException();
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

// Files saved in DayByDay, by ID. The one named "question" belongs to a question.
internal sealed class AttachmentsFake : IAttachmentService
{
    public Dictionary<string, (string FileName, string ContentType, byte[] Content)> Files { get; } = [];
    public List<string> Reads { get; } = [];

    public Task<AttachmentContentDto> Read(string attachmentId, string? missingScope, CancellationToken ct)
    {
        Reads.Add(attachmentId);
        if (attachmentId == "question" && missingScope != null)
        {
            throw ApiErrorException.MissingScope(missingScope);
        }
        if (!Files.TryGetValue(attachmentId, out var file))
        {
            throw new ApiErrorException("attachment_missing", 404);
        }
        var info = new AttachmentDto(
            attachmentId,
            attachmentId == "question" ? "question" : "task",
            "owner",
            file.FileName,
            file.ContentType,
            file.Content.Length,
            "",
            DateTimeOffset.UnixEpoch
        );
        return Task.FromResult(new AttachmentContentDto(info, Convert.ToBase64String(file.Content)));
    }

    public Task<string> Add(
        string kind,
        string ownerId,
        AttachmentCreateRequestDto file,
        CancellationToken ct
    ) => throw new NotSupportedException();

    public Task<AttachmentDto[]> List(string kind, string ownerId, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<bool> Delete(string attachmentId, string? missingScope, CancellationToken ct) =>
        throw new NotSupportedException();
}
