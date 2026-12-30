using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;

namespace DayByDay.Messages.Business.Conversation.Gmail;

// Search, read and organize the mailbox. Each method is one Gmail call. Callers validate IDs first.
internal sealed partial class GmailProvider
{
    private const string MetadataFields = "id,threadId,labelIds,snippet,internalDate,payload/headers";
    private static readonly string[] SummaryHeaders =
    [
        "From",
        "To",
        "Subject",
        "Date",
        "Message-ID",
        EmailMime.Reference,
    ];

    private sealed record Ref(string? Id);

    private sealed record MessagePage(Ref[]? Messages, string? NextPageToken, long? ResultSizeEstimate);

    private sealed record DraftPage(Ref[]? Drafts, string? NextPageToken, long? ResultSizeEstimate);

    private sealed record AttachmentData(string? Data, long Size);

    private sealed record LabelList(EmailLabel[]? Labels);

    private static EmailIdPage Page(
        Ref[]? items,
        Func<string?, bool> valid,
        int limit,
        string? next,
        long? estimate
    ) =>
        new(
            (items ?? [])
                .Select(item => item.Id)
                .Where(valid)
                .Distinct(StringComparer.Ordinal)
                .Take(limit)
                .ToArray()!,
            string.IsNullOrEmpty(next) ? null : next,
            (int)Math.Clamp(estimate ?? 0, 0, int.MaxValue)
        );

    public async Task<EmailIdPage> List(
        string token,
        string? query,
        string[] labels,
        bool spamTrash,
        string? page,
        int limit,
        CancellationToken ct
    )
    {
        var parameters = new List<KeyValuePair<string, StringValues>>
        {
            new("maxResults", Number(limit)),
            new("fields", "messages(id,threadId),nextPageToken,resultSizeEstimate"),
        };
        if (!string.IsNullOrEmpty(query))
        {
            parameters.Add(new("q", query));
        }
        if (labels.Length > 0)
        {
            parameters.Add(new("labelIds", labels));
        }
        if (spamTrash)
        {
            parameters.Add(new("includeSpamTrash", "true"));
        }
        if (page != null)
        {
            parameters.Add(new("pageToken", page));
        }
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            Query(Root + "/messages", [.. parameters])
        );
        using var response = await Call(request, token, ct);
        var found = await Read<MessagePage>(response, ct);
        return Page(found.Messages, ValidId, limit, found.NextPageToken, found.ResultSizeEstimate);
    }

    // Headers, labels and the snippet only. The body stays at Gmail.
    public async Task<EmailItem> Metadata(string token, string id, CancellationToken ct)
    {
        var url = Query(
            $"{Root}/messages/{id}",
            new("format", "metadata"),
            new("metadataHeaders", SummaryHeaders),
            new("fields", MetadataFields)
        );
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await Call(request, token, ct);
        var message = await Read<EmailItem>(response, ct);
        return message.Id == id && ValidId(message.ThreadId) ? message : throw Unavailable();
    }

    // Up to five reads at a time. A message removed since the list was read is skipped.
    public async Task<EmailItem[]> MetadataMany(string token, string[] ids, CancellationToken ct)
    {
        var found = new EmailItem?[ids.Length];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, ids.Length),
            new ParallelOptions { MaxDegreeOfParallelism = 5, CancellationToken = ct },
            async (index, token2) =>
            {
                try
                {
                    found[index] = await Metadata(token, ids[index], token2);
                }
                catch (ApiErrorException error) when (error.Message == "email_missing") { }
            }
        );
        return found.OfType<EmailItem>().ToArray();
    }

    public async Task<EmailConversation> GetThread(string token, string id, bool full, CancellationToken ct)
    {
        var url = full
            ? $"{Root}/threads/{id}?format=full"
            : Query(
                $"{Root}/threads/{id}",
                new("format", "metadata"),
                new("metadataHeaders", SummaryHeaders),
                new("fields", $"id,messages({MetadataFields})")
            );
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await Call(request, token, ct);
        var thread = await Read<EmailConversation>(response, ct);
        return thread.Id == id && thread.Messages?.All(message => ValidId(message.Id)) != false
            ? thread
            : throw Unavailable();
    }

    // Attachment IDs change between reads, so callers fetch the message first and use its current ID.
    public async Task<byte[]> Attachment(
        string token,
        string message,
        string attachment,
        CancellationToken ct
    )
    {
        if (!ValidToken(attachment))
        {
            throw Unavailable();
        }
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{Root}/messages/{message}/attachments/{attachment}?fields=data,size"
        );
        using var response = await Call(request, token, ct, SendLimit);
        var data = await Read<AttachmentData>(response, ct);
        return EmailMime.Decode(data.Data) ?? throw Unavailable();
    }

    public async Task<EmailLabel[]> Labels(string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Root + "/labels");
        using var response = await Call(request, token, ct);
        return (await Read<LabelList>(response, ct)).Labels ?? [];
    }

    public async Task<EmailLabel> GetLabel(string token, string id, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Root}/labels/{id}");
        using var response = await Call(request, token, ct);
        var label = await Read<EmailLabel>(response, ct);
        return label.Id == id ? label : throw Unavailable();
    }

    // A name that already exists answers 409, reported as email_label_exists.
    public async Task<EmailLabel> CreateLabel(string token, EmailLabelEdit label, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Root + "/labels")
        {
            Content = Json(label),
        };
        using var response = await Call(request, token, ct, conflict: "email_label_exists");
        var created = await Read<EmailLabel>(response, ct);
        return ValidLabelId(created.Id) ? created : throw Unavailable();
    }

    public async Task<EmailLabel> PatchLabel(
        string token,
        string id,
        EmailLabelEdit label,
        CancellationToken ct
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"{Root}/labels/{id}")
        {
            Content = Json(label),
        };
        using var response = await Call(request, token, ct, conflict: "email_label_exists");
        return await Read<EmailLabel>(response, ct);
    }

    // Removes the label from every message. The messages stay in the mailbox.
    public async Task DeleteLabel(string token, string id, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{Root}/labels/{id}");
        using var response = await Call(request, token, ct);
    }

    public async Task<EmailIdPage> Drafts(
        string token,
        string? query,
        string? page,
        int limit,
        CancellationToken ct
    )
    {
        var parameters = new List<KeyValuePair<string, StringValues>>
        {
            new("maxResults", Number(limit)),
            new("fields", "drafts(id),nextPageToken,resultSizeEstimate"),
        };
        if (!string.IsNullOrEmpty(query))
        {
            parameters.Add(new("q", query));
        }
        if (page != null)
        {
            parameters.Add(new("pageToken", page));
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, Query(Root + "/drafts", [.. parameters]));
        using var response = await Call(request, token, ct);
        var found = await Read<DraftPage>(response, ct);
        return Page(found.Drafts, ValidDraftId, limit, found.NextPageToken, found.ResultSizeEstimate);
    }

    public async Task<EmailDraftItem> GetDraft(string token, string id, bool full, CancellationToken ct)
    {
        var url = full
            ? $"{Root}/drafts/{id}?format=full"
            : Query(
                $"{Root}/drafts/{id}",
                new("format", "metadata"),
                new("metadataHeaders", SummaryHeaders),
                new("fields", $"id,message({MetadataFields})")
            );
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await Call(request, token, ct);
        var draft = await Read<EmailDraftItem>(response, ct);
        return
            draft.Id == id && draft.Message is { } message && ValidId(message.Id) && ValidId(message.ThreadId)
            ? draft
            : throw Unavailable();
    }

    public async Task<EmailDraftItem> CreateDraft(
        string token,
        byte[] message,
        string? threadId,
        CancellationToken ct
    )
    {
        using var content = Media(message, new { message = threadId == null ? null : new { threadId } });
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            Upload + "/drafts?uploadType=multipart&fields=id,message(id,threadId)"
        )
        {
            Content = content,
        };
        using var response = await Call(request, token, ct, SendLimit);
        return Saved(await Read<EmailDraftItem>(response, ct));
    }

    public async Task<EmailDraftItem> UpdateDraft(
        string token,
        string id,
        byte[] message,
        string? threadId,
        CancellationToken ct
    )
    {
        using var content = Media(message, new { id, message = threadId == null ? null : new { threadId } });
        using var request = new HttpRequestMessage(
            HttpMethod.Put,
            Upload + $"/drafts/{id}?uploadType=multipart&fields=id,message(id,threadId)"
        )
        {
            Content = content,
        };
        using var response = await Call(request, token, ct, SendLimit);
        return Saved(await Read<EmailDraftItem>(response, ct));
    }

    private static EmailDraftItem Saved(EmailDraftItem draft) =>
        ValidDraftId(draft.Id) && ValidId(draft.Message?.Id) && ValidId(draft.Message?.ThreadId)
            ? draft
            : throw Unavailable();

    // Like Send, a lost response may still mean the draft went out. Never resend it.
    public async Task<EmailSent> SendDraft(string token, string id, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Root + "/drafts/send?fields=id,threadId")
        {
            Content = Json(new { id }),
        };
        HttpResponseMessage response;
        try
        {
            response = await Call(request, token, ct, SendLimit);
        }
        catch (ApiErrorException error) when (error.Message == "email_unavailable")
        {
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

    // Deleting a draft is permanent. Gmail does not move drafts to Trash.
    public async Task DeleteDraft(string token, string id, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{Root}/drafts/{id}");
        using var response = await Call(request, token, ct);
    }

    public async Task Modify(
        string token,
        string[] messages,
        string[] add,
        string[] remove,
        CancellationToken ct
    )
    {
        // One message uses its own route so that a missing ID answers 404 instead of being skipped.
        var single = messages.Length == 1;
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            single ? $"{Root}/messages/{messages[0]}/modify?fields=id" : Root + "/messages/batchModify"
        )
        {
            Content = Json(
                single
                    ? new { addLabelIds = add, removeLabelIds = remove }
                    : (object)
                        new
                        {
                            ids = messages,
                            addLabelIds = add,
                            removeLabelIds = remove,
                        }
            ),
        };
        using var response = await Call(request, token, ct);
    }

    public async Task ModifyThread(
        string token,
        string id,
        string[] add,
        string[] remove,
        CancellationToken ct
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Root}/threads/{id}/modify?fields=id")
        {
            Content = Json(new { addLabelIds = add, removeLabelIds = remove }),
        };
        using var response = await Call(request, token, ct);
    }

    // Trash or restore one message or a whole conversation. Gmail empties Trash after 30 days.
    public async Task Trash(string token, bool thread, string id, bool trashed, CancellationToken ct)
    {
        var kind = thread ? "threads" : "messages";
        var action = trashed ? "trash" : "untrash";
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Root}/{kind}/{id}/{action}?fields=id");
        using var response = await Call(request, token, ct);
    }

    private static bool ValidDraftId(string? id) =>
        id is { Length: > 0 and <= 128 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static bool ValidLabelId(string? id) =>
        id is { Length: > 0 and <= 128 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static bool ValidToken(string? value) =>
        value is { Length: > 0 and <= 4096 }
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Query(string url, params KeyValuePair<string, StringValues>[] values) =>
        QueryHelpers.AddQueryString(url, values);

    private static ByteArrayContent Json(object value)
    {
        var content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "UTF-8" };
        return content;
    }

    // RFC 822 bytes alone, or with a JSON metadata part for a conversation or draft. Content lengths stay known.
    private static HttpContent Media(byte[] message, object? metadata)
    {
        var media = new ByteArrayContent(message);
        media.Headers.ContentType = new MediaTypeHeaderValue("message/rfc822");
        if (metadata == null)
        {
            return media;
        }
        var related = new MultipartContent(
            "related",
            "daybyday-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))
        )
        {
            Json(metadata),
            media,
        };
        return related;
    }

    private static string UploadType(HttpContent content) =>
        content is MultipartContent ? "multipart" : "media";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };
}
