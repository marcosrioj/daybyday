using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Sync;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Mail.Business.Message.Google;

// Gmail REST for the connected owner only. Message content stays out of diagnostics.
// Reading and organizing the mailbox live in GoogleMail.Mailbox.cs.
internal sealed partial class GoogleMail(HttpClient client)
{
    private const string Root = "https://gmail.googleapis.com/gmail/v1/users/me";
    private const string Upload = "https://gmail.googleapis.com/upload/gmail/v1/users/me";
    private const int MaxHistoryPages = 5;

    // Reads stay short. Sending may upload attachments, so it has longer within the client's limit.
    internal static readonly TimeSpan CallLimit = TimeSpan.FromSeconds(20);
    internal static readonly TimeSpan SendLimit = TimeSpan.FromSeconds(110);

    internal sealed record Sent(string Id, string ThreadId);

    internal sealed record Watch(string HistoryId, string Expiration);

    internal sealed record Profile(string EmailAddress, string HistoryId);

    internal sealed record HistoryPage(HistoryRecord[]? History, string? NextPageToken, string? HistoryId);

    internal sealed record HistoryRecord(string? Id, Added[]? MessagesAdded);

    internal sealed record Added(MessageRef? Message);

    internal sealed record MessageRef(string? Id, string[]? LabelIds);

    internal sealed record Message(
        string Id,
        string ThreadId,
        string[]? LabelIds,
        string? Snippet,
        string? InternalDate,
        Part? Payload
    );

    internal sealed record Part(
        string? MimeType,
        string? Filename,
        Header[]? Headers,
        Body? Body,
        Part[]? Parts,
        string? PartId = null
    );

    internal sealed record Header(string Name, string Value);

    // Large parts carry an AttachmentId instead of inline Data.
    internal sealed record Body(string? Data, string? AttachmentId = null, long Size = 0);

    internal sealed record HistoryMessage(string Id, MailProgress Before);

    internal sealed record Changes(HistoryMessage[] Messages, ulong Latest, MailProgress? Next);

    // The media upload accepts the RFC 822 bytes directly, without a base64url copy in JSON.
    // A reply names its conversation in a JSON part of a multipart upload.
    public async Task<Sent> Send(string token, byte[] message, CancellationToken ct, string? threadId = null)
    {
        using var content = Media(message, threadId == null ? null : new { threadId });
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            Upload + $"/messages/send?uploadType={UploadType(content)}&fields=id,threadId"
        )
        {
            Content = content,
        };
        HttpResponseMessage response;
        try
        {
            response = await Call(request, token, ct, SendLimit);
        }
        catch (ApiErrorException error) when (error.Message == "gmail_unavailable")
        {
            // Gmail may have sent the message even though the response was lost. Never resend it.
            throw new ApiErrorException("gmail_send_unconfirmed", 502);
        }
        using (response)
        {
            var sent = await Read<Sent>(response, ct);
            return ValidId(sent.Id) && ValidId(sent.ThreadId)
                ? sent
                : throw new ApiErrorException("gmail_send_unconfirmed", 502);
        }
    }

    public async Task<(ulong HistoryId, DateTimeOffset ExpiresUtc)> StartWatch(
        string token,
        string topic,
        CancellationToken ct
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Root + "/watch")
        {
            Content = JsonContent.Create(
                new
                {
                    topicName = topic,
                    labelIds = new[] { "INBOX" },
                    labelFilterBehavior = "INCLUDE",
                }
            ),
        };
        using var response = await Call(request, token, ct);
        var watch = await Read<Watch>(response, ct);
        if (
            !ulong.TryParse(watch.HistoryId, out var history)
            || !long.TryParse(watch.Expiration, out var expiration)
            || expiration <= 0
        )
        {
            throw Unavailable();
        }
        return (history, DateTimeOffset.FromUnixTimeMilliseconds(expiration));
    }

    public async Task StopWatch(string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Root + "/stop");
        using var response = await Call(request, token, ct);
    }

    public async Task<ulong> Latest(string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            Root + "/profile?fields=emailAddress,historyId"
        );
        using var response = await Call(request, token, ct);
        var profile = await Read<Profile>(response, ct);
        return ulong.TryParse(profile.HistoryId, out var history) ? history : throw Unavailable();
    }

    // List new inbox messages since the cursor. Null means the cursor is too old to resume.
    public async Task<Changes?> History(string token, MailProgress position, int limit, CancellationToken ct)
    {
        var messages = new List<HistoryMessage>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var page = position.PageToken;
        var resumeAt = position.NextMessage;
        var start = position.Start;
        var latest = start;
        var next = position;
        for (var i = 0; i < MaxHistoryPages; i++)
        {
            HistoryPage result;
            try
            {
                result = await ReadHistoryPage(token, start, page, ct);
            }
            catch (ApiErrorException error) when (page != null && error.Status is 404 or 422)
            {
                // Only an empty run is safe to rewind without a record ID. A page-token
                // error alone must never cause the mailbox cursor to jump to the latest ID.
                if (i == 0 && position.EmptyPages)
                {
                    page = null;
                    next = new MailProgress(start);
                    continue;
                }
                throw Unavailable();
            }
            catch (ApiErrorException error) when (error.Status == 404)
            {
                return null;
            }
            if (ulong.TryParse(result.HistoryId, out var current) && current > latest)
            {
                latest = current;
            }
            // Gmail orders records by ID. The top-level historyId may already be ahead of
            // every page in this batch, so only use it when the final page is exhausted.
            var before = next with { NextMessage = null };
            var partial = false;
            foreach (var record in result.History ?? [])
            {
                foreach (var added in record.MessagesAdded ?? [])
                {
                    if (added.Message?.Id is not { } id || !ValidId(id) || !seen.Add(id))
                    {
                        continue;
                    }
                    if (resumeAt != null && resumeAt != id)
                    {
                        partial = true;
                        continue;
                    }
                    var checkpoint = partial ? before with { NextMessage = id } : before;
                    resumeAt = null;
                    if (messages.Count == limit)
                    {
                        return new Changes(messages.ToArray(), latest, checkpoint);
                    }
                    messages.Add(new HistoryMessage(id, checkpoint));
                    partial = true;
                }
                if (ulong.TryParse(record.Id, out var completed) && completed > before.Start)
                {
                    before = new MailProgress(completed);
                    partial = false;
                }
            }
            if (resumeAt != null)
            {
                // Do not skip or replay an interrupted record if it no longer matches.
                throw Unavailable();
            }
            if (string.IsNullOrEmpty(result.NextPageToken))
            {
                return new Changes(messages.ToArray(), latest, null);
            }
            page = result.NextPageToken;
            next =
                !partial && before.Start > start
                    ? before
                    : new MailProgress(
                        start,
                        page,
                        EmptyPages: seen.Count == 0 && (position.PageToken == null || position.EmptyPages)
                    );
            if (messages.Count == limit)
            {
                break;
            }
        }
        return new Changes(messages.ToArray(), latest, next);
    }

    private async Task<HistoryPage> ReadHistoryPage(
        string token,
        ulong start,
        string? page,
        CancellationToken ct
    )
    {
        var url = QueryHelpers.AddQueryString(
            Root + "/history",
            new Dictionary<string, string?>
            {
                ["startHistoryId"] = start.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["historyTypes"] = "messageAdded",
                ["labelId"] = "INBOX",
                ["maxResults"] = "100",
                ["fields"] = "history(id,messagesAdded(message(id))),nextPageToken,historyId",
            }
        );
        if (page != null)
        {
            url = QueryHelpers.AddQueryString(url, "pageToken", page);
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await Call(request, token, ct);
        return await Read<HistoryPage>(response, ct);
    }

    public async Task<Message> Get(string token, string id, CancellationToken ct)
    {
        if (!ValidId(id))
        {
            throw new ApiErrorException("invalid_mail");
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Root}/messages/{id}?format=full");
        using var response = await Call(request, token, ct);
        var message = await Read<Message>(response, ct);
        return message.Id == id && ValidId(message.ThreadId) ? message : throw Unavailable();
    }

    internal static bool ValidId(string? id) =>
        id is { Length: > 0 and <= 128 } && id.All(char.IsAsciiLetterOrDigit);

    private async Task<HttpResponseMessage> Call(
        HttpRequestMessage request,
        string token,
        CancellationToken ct,
        TimeSpan? limit = null,
        string? conflict = null
    )
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(limit ?? CallLimit);
        try
        {
            var response = await client.SendAsync(request, deadline.Token);
            if (response.IsSuccessStatusCode)
            {
                return response;
            }
            response.Dispose();
            throw response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => new ApiErrorException("google_reconnect", 503),
                HttpStatusCode.Forbidden => new ApiErrorException("gmail_denied"),
                HttpStatusCode.TooManyRequests => new ApiErrorException("gmail_busy", 503),
                HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => new ApiErrorException(
                    "invalid_mail"
                ),
                HttpStatusCode.NotFound or HttpStatusCode.Gone => new ApiErrorException("gmail_missing", 404),
                HttpStatusCode.Conflict when conflict != null => new ApiErrorException(conflict, 409),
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
        catch (Exception error) when (error is JsonException or HttpRequestException)
        {
            throw Unavailable();
        }
    }

    private static ApiErrorException Unavailable() => new("gmail_unavailable", 502);
}
