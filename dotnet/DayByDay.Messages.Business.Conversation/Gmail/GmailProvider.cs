using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using Microsoft.AspNetCore.WebUtilities;

namespace DayByDay.Messages.Business.Conversation.Gmail;

// Gmail as a mail provider, over its REST API. Message content stays out of diagnostics.
// Reading and organizing the mailbox live in GmailProvider.Mailbox.cs.
internal sealed partial class GmailProvider(HttpClient client, GmailPush push)
    : IEmailReader,
        IEmailSender,
        IEmailDrafts,
        IEmailLabels,
        IEmailOrganizer,
        IEmailFeed,
        IEmailWatch
{
    public const string ProviderId = "google";
    private const string Root = "https://gmail.googleapis.com/gmail/v1/users/me";
    private const string Upload = "https://gmail.googleapis.com/upload/gmail/v1/users/me";
    private const int MaxHistoryPages = 5;

    // The sent messages that are looked at for one whose answer was lost.
    private const int MaxSent = 50;
    private const string HistoryFields =
        "history(id,messagesAdded(message(id,labelIds)),messagesDeleted(message(id)),labelsAdded(message(id),labelIds),labelsRemoved(message(id),labelIds)),nextPageToken,historyId";

    // Reads stay short. Sending may upload attachments, so it has longer within the client's limit.
    internal static readonly TimeSpan CallLimit = TimeSpan.FromSeconds(20);
    internal static readonly TimeSpan SendLimit = TimeSpan.FromSeconds(110);

    private sealed record Watch(string HistoryId, string Expiration);

    private sealed record Profile(string EmailAddress, string HistoryId);

    private sealed record HistoryPage(HistoryRecord[]? History, string? NextPageToken, string? HistoryId);

    private sealed record HistoryRecord(
        string? Id,
        Entry[]? MessagesAdded,
        Entry[]? MessagesDeleted,
        Entry[]? LabelsAdded,
        Entry[]? LabelsRemoved
    );

    // LabelIds are the ones that were added or removed. A message can carry those that it has.
    private sealed record Entry(MessageRef? Message, string[]? LabelIds);

    private sealed record MessageRef(string? Id, string[]? LabelIds);

    // A position in the mailbox: the last history record that was read, and the page after it while no record on the page
    // before had an ID.
    internal sealed record HistoryPosition(ulong Start, string? PageToken = null)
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

    public string? WebLink(string email, string threadId) =>
        $"https://mail.google.com/mail/?authuser={Uri.EscapeDataString(email)}#all/{threadId}";

    public bool IsUserLabel(string id) => id.StartsWith("Label_", StringComparison.Ordinal);

    // The media upload accepts the RFC 822 bytes directly, without a base64url copy in JSON.
    // A reply names its conversation in a JSON part of a multipart upload.
    public async Task<EmailSent> Send(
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
        catch (ApiErrorException error) when (error.Message == "email_unavailable")
        {
            // Gmail may have sent the message even though the response was lost. Never resend it.
            throw new ApiErrorException("email_send_unconfirmed", 502);
        }
        using (response)
        {
            var sent = await Read<EmailSent>(response, ct);
            return ValidId(sent.Id) && ValidId(sent.ThreadId)
                ? sent
                : throw new ApiErrorException("email_send_unconfirmed", 502);
        }
    }

    public async Task<EmailWatch> StartWatch(string token, CancellationToken ct)
    {
        var topic = push.Topic ?? throw new ApiErrorException("email_push_unconfigured");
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

    // Gmail keeps a limited history, so a position can be too old to resume. Nothing is ever skipped: what was read before
    // can come again, and the caller knows each message by its ID.
    public async Task<EmailChanges?> Changes(string token, string from, CancellationToken ct)
    {
        var position = HistoryPosition.Parse(from);
        var found = new List<EmailChange>();
        for (var read = 0; read < MaxHistoryPages; read++)
        {
            HistoryPage page;
            try
            {
                page = await ReadHistoryPage(token, position, ct);
            }
            catch (ApiErrorException error) when (position.PageToken != null && error.Status is 404 or 422)
            {
                // A page token ends by itself. The page is found again from the record before it.
                position = position with { PageToken = null };
                continue;
            }
            catch (ApiErrorException error) when (error.Status == 404)
            {
                return null;
            }
            found.AddRange((page.History ?? []).SelectMany(Changed));
            // Gmail orders records by ID. The historyId of the page may already be ahead of them, so it only counts when
            // the last page was read.
            var last = (page.History ?? []).Select(record => Number(record.Id)).Append(position.Start).Max();
            if (string.IsNullOrEmpty(page.NextPageToken))
            {
                var latest = Math.Max(last, Number(page.HistoryId));
                return new(found.ToArray(), new HistoryPosition(latest).Text(), More: false);
            }
            // A record that was read is preferred to a page token.
            position = last > position.Start ? new(last) : new(position.Start, page.NextPageToken);
        }
        return new(found.ToArray(), position.Text(), More: true);
    }

    private static ulong Number(string? value) => ulong.TryParse(value, out var number) ? number : 0;

    private static IEnumerable<EmailChange> Changed(HistoryRecord record)
    {
        IEnumerable<EmailChange> Of(string kind, Entry[]? entries) =>
            (entries ?? [])
                .Where(entry => ValidId(entry.Message?.Id))
                .Select(entry => new EmailChange(
                    kind,
                    entry.Message!.Id!,
                    entry.LabelIds ?? (kind == EmailChange.Arrived ? entry.Message.LabelIds : null) ?? []
                ));
        return
        [
            .. Of(EmailChange.Arrived, record.MessagesAdded),
            .. Of(EmailChange.Labelled, record.LabelsAdded),
            .. Of(EmailChange.Unlabelled, record.LabelsRemoved),
            .. Of(EmailChange.Gone, record.MessagesDeleted),
        ];
    }

    private async Task<HistoryPage> ReadHistoryPage(
        string token,
        HistoryPosition position,
        CancellationToken ct
    )
    {
        var url = QueryHelpers.AddQueryString(
            Root + "/history",
            new Dictionary<string, string?>
            {
                ["startHistoryId"] = position.Start.ToString(
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                ["maxResults"] = "100",
                ["fields"] = HistoryFields,
            }
        );
        if (position.PageToken != null)
        {
            url = QueryHelpers.AddQueryString(url, "pageToken", position.PageToken);
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await Call(request, token, ct);
        return await Read<HistoryPage>(response, ct);
    }

    // What came of a message whose answer was lost. Gmail does not search this header, so the newest sent messages since
    // then are looked at one by one.
    public async Task<EmailItem?> FindSent(
        string token,
        string reference,
        DateTimeOffset since,
        CancellationToken ct
    )
    {
        var page = await List(
            token,
            $"after:{since.ToUnixTimeSeconds() - 60}",
            ["SENT"],
            spamTrash: true,
            null,
            MaxSent,
            ct
        );
        return (await MetadataMany(token, page.Ids, ct)).FirstOrDefault(message =>
            EmailMime.Find(message.Payload, EmailMime.Reference)?.Trim() == reference
        );
    }

    public string Query(EmailFilter filter)
    {
        List<string> parts = [];
        if (filter.Text != null)
        {
            // Gmail reads these as operators. Letters and digits are what a plain search needs.
            parts.AddRange(
                filter
                    .Text.Split(
                        [' ', '\t', '\r', '\n', ':', '"', '(', ')', '{', '}', '-', '\\'],
                        StringSplitOptions.RemoveEmptyEntries
                    )
                    .Where(word => word is not ("OR" or "AND"))
            );
        }
        if (filter.Unread)
        {
            parts.Add("is:unread");
        }
        if (filter.Received)
        {
            parts.Add("-in:sent -in:drafts");
        }
        if (filter.Inbox)
        {
            parts.Add("in:inbox");
        }
        if (filter.Since is { } since)
        {
            parts.Add($"after:{since.ToUnixTimeSeconds()}");
        }
        if (filter.Before is { } before)
        {
            parts.Add($"before:{before.ToUnixTimeSeconds()}");
        }
        return string.Join(' ', parts);
    }

    // Gmail writes its own result above everything that came with the message, and takes away a header that names Gmail and
    // is not its own. DMARC says it for the domain in From. Without it a signature of that same domain counts.
    public bool Verified(EmailItem message)
    {
        var result = EmailMime.Find(message.Payload, "Authentication-Results");
        if (
            result == null
            || !result.TrimStart().StartsWith("mx.google.com;", StringComparison.OrdinalIgnoreCase)
            || EmailMime.Address(EmailMime.Find(message.Payload, "From")) is not { } from
        )
        {
            return false;
        }
        var domain = from[(from.LastIndexOf('@') + 1)..];
        return result
            .Split(';')
            .Select(part => part.Trim().ToLowerInvariant())
            .Any(part =>
                part.StartsWith("dmarc=pass", StringComparison.Ordinal)
                    ? Named(part, "header.from=") is { } name && Speaks(name, domain)
                    : part.StartsWith("dkim=pass", StringComparison.Ordinal)
                        && Named(part, "header.i=@") is { } signer
                        && Speaks(signer, domain)
            );
    }

    private static string? Named(string part, string name)
    {
        var start = part.IndexOf(name, StringComparison.Ordinal);
        return start < 0 ? null : part[(start + name.Length)..].Split([' ', '\t', '\r', '\n', '"'], 2)[0];
    }

    // The same domain, or one that it belongs to.
    private static bool Speaks(string signed, string domain) =>
        signed.Contains('.') && (domain == signed || domain.EndsWith("." + signed, StringComparison.Ordinal));

    public async Task<EmailItem> Get(string token, string id, CancellationToken ct)
    {
        if (!ValidId(id))
        {
            throw ApiErrorException.Rejected(
                "invalid_message",
                "messageId",
                "Use a message ID of this mailbox."
            );
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Root}/messages/{id}?format=full");
        using var response = await Call(request, token, ct);
        var message = await Read<EmailItem>(response, ct);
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
                HttpStatusCode.Forbidden => new ApiErrorException("email_denied"),
                HttpStatusCode.TooManyRequests => new ApiErrorException("email_busy", 503),
                HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => new ApiErrorException(
                    "invalid_message"
                )
                {
                    Details = new Dictionary<string, object?>
                    {
                        ["reason"] =
                            "The mail service did not accept it. Check the IDs, addresses and labels.",
                    },
                },
                HttpStatusCode.NotFound or HttpStatusCode.Gone => new ApiErrorException("email_missing", 404),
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
        new("email_unavailable", 502)
        {
            Details = new Dictionary<string, object?> { ["provider"] = ProviderId },
        };
}
