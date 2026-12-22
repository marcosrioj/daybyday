using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Mailbox;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Mail.Business.Message.Google;

// Gmail as a mail provider, over its REST API. Message content stays out of diagnostics.
// Reading and organizing the mailbox live in GoogleMail.Mailbox.cs.
internal sealed partial class GoogleMail(HttpClient client, GooglePush push) : IMailProvider
{
    public const string ProviderId = "google";
    private const string Root = "https://gmail.googleapis.com/gmail/v1/users/me";
    private const string Upload = "https://gmail.googleapis.com/upload/gmail/v1/users/me";
    private const int MaxHistoryPages = 5;

    // Reads stay short. Sending may upload attachments, so it has longer within the client's limit.
    internal static readonly TimeSpan CallLimit = TimeSpan.FromSeconds(20);
    internal static readonly TimeSpan SendLimit = TimeSpan.FromSeconds(110);

    private sealed record Watch(string HistoryId, string Expiration);

    private sealed record Profile(string EmailAddress, string HistoryId);

    private sealed record HistoryPage(HistoryRecord[]? History, string? NextPageToken, string? HistoryId);

    private sealed record HistoryRecord(string? Id, Added[]? MessagesAdded);

    private sealed record Added(MessageRef? Message);

    private sealed record MessageRef(string? Id);

    // A position in the mailbox. A completed history record is preferred to a temporary page token. A single record can
    // contain more than one batch of messages.
    internal sealed record HistoryPosition(
        ulong Start,
        string? PageToken = null,
        string? NextMessage = null,
        bool EmptyPages = false
    )
    {
        public string Text() => JsonSerializer.Serialize(this);

        public static HistoryPosition Parse(string text)
        {
            try
            {
                return JsonSerializer.Deserialize<HistoryPosition>(text) ?? throw Unavailable();
            }
            catch (JsonException)
            {
                throw Unavailable();
            }
        }
    }

    public string Id => ProviderId;

    public string Source => "gmail";

    public bool CanWatch => push.Ready;

    public string WebLink(string email, string threadId) =>
        $"https://mail.google.com/mail/?authuser={Uri.EscapeDataString(email)}#all/{threadId}";

    public bool IsUserLabel(string id) => id.StartsWith("Label_", StringComparison.Ordinal);

    // The media upload accepts the RFC 822 bytes directly, without a base64url copy in JSON.
    // A reply names its conversation in a JSON part of a multipart upload.
    public async Task<MailSent> Send(
        string token,
        byte[] message,
        CancellationToken ct,
        string? threadId = null
    )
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
        catch (ApiErrorException error) when (error.Message == "mail_unavailable")
        {
            // Gmail may have sent the message even though the response was lost. Never resend it.
            throw new ApiErrorException("mail_send_unconfirmed", 502);
        }
        using (response)
        {
            var sent = await Read<MailSent>(response, ct);
            return ValidId(sent.Id) && ValidId(sent.ThreadId)
                ? sent
                : throw new ApiErrorException("mail_send_unconfirmed", 502);
        }
    }

    public async Task<MailWatch> StartWatch(string token, CancellationToken ct)
    {
        var topic = push.Topic ?? throw new ApiErrorException("mail_push_unconfigured");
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
        return new(new HistoryPosition(history).Text(), DateTimeOffset.FromUnixTimeMilliseconds(expiration));
    }

    public async Task StopWatch(string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Root + "/stop");
        using var response = await Call(request, token, ct);
    }

    public async Task<string> Latest(string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            Root + "/profile?fields=emailAddress,historyId"
        );
        using var response = await Call(request, token, ct);
        var profile = await Read<Profile>(response, ct);
        return ulong.TryParse(profile.HistoryId, out var history)
            ? new HistoryPosition(history).Text()
            : throw Unavailable();
    }

    public bool Covers(string position, string reported) =>
        HistoryPosition.Parse(position).Start >= HistoryPosition.Parse(reported).Start;

    // Gmail keeps a limited history, so a position can be too old to resume.
    public async Task<MailChanges?> Changes(string token, string from, int limit, CancellationToken ct)
    {
        var position = HistoryPosition.Parse(from);
        var messages = new List<MailArrival>();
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
                    next = new HistoryPosition(start);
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
                        return Result(checkpoint);
                    }
                    messages.Add(new MailArrival(id, checkpoint.Text()));
                    partial = true;
                }
                if (ulong.TryParse(record.Id, out var completed) && completed > before.Start)
                {
                    before = new HistoryPosition(completed);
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
                return Result(null);
            }
            page = result.NextPageToken;
            next =
                !partial && before.Start > start
                    ? before
                    : new HistoryPosition(
                        start,
                        page,
                        EmptyPages: seen.Count == 0 && (position.PageToken == null || position.EmptyPages)
                    );
            if (messages.Count == limit)
            {
                break;
            }
        }
        return Result(next);

        MailChanges Result(HistoryPosition? resume) =>
            new(messages.ToArray(), new HistoryPosition(latest).Text(), resume?.Text());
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

    public async Task<MailItem> Get(string token, string id, CancellationToken ct)
    {
        if (!ValidId(id))
        {
            throw ApiErrorException.Rejected(
                "invalid_mail",
                "messageId",
                "Use a message ID from mail_search."
            );
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Root}/messages/{id}?format=full");
        using var response = await Call(request, token, ct);
        var message = await Read<MailItem>(response, ct);
        return message.Id == id && ValidId(message.ThreadId) ? message : throw Unavailable();
    }

    private static bool ValidId(string? id) =>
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
                HttpStatusCode.Unauthorized => new ApiErrorException("provider_reconnect", 503),
                HttpStatusCode.Forbidden => new ApiErrorException("mail_denied"),
                HttpStatusCode.TooManyRequests => new ApiErrorException("mail_busy", 503),
                HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => new ApiErrorException(
                    "invalid_mail"
                )
                {
                    Details = new Dictionary<string, object?>
                    {
                        ["reason"] =
                            "The mail provider did not accept it. Check the IDs, addresses and labels.",
                    },
                },
                HttpStatusCode.NotFound or HttpStatusCode.Gone => new ApiErrorException("mail_missing", 404),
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

    private static ApiErrorException Unavailable() =>
        new("mail_unavailable", 502)
        {
            Details = new Dictionary<string, object?> { ["provider"] = ProviderId },
        };
}
