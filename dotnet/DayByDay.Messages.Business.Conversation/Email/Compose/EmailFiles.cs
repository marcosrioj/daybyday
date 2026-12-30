using System.Net.Http.Headers;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Security.Constants;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Email.Compose;

// Read the files that a message names instead of carrying: those of a task, event or question in DayByDay, those of a saved
// email and those of a message in the mailbox. Everything is read before anything is sent, so a file that is missing or too large sends nothing.
internal sealed class EmailFiles(
    IAttachmentService attachments,
    IVariables variables,
    ICurrentUser user,
    MessageStore store,
    Mailboxes mailboxes,
    EmailParcels parcels
)
{
    // The most files of one message and the most bytes they hold together. Reason replaces the usual words of the error.
    public sealed record Limits(int Files, long Bytes, string? Reason = null)
    {
        public ApiErrorException Exceeded() =>
            Reason == null ? EmailRules.TooLarge(Files, Bytes) : EmailRules.TooLarge(Reason);
    }

    // What the admin allows now.
    public Limits Current =>
        new(variables.Count(Variables.EmailFiles), variables.Count(Variables.EmailFilesMib) * 1024L * 1024);

    // The files in the order of the request.
    public async Task<EmailRules.Attachment[]> Read(
        EmailSession mailbox,
        EmailRules.Upload[] uploads,
        Limits limits,
        CancellationToken ct
    )
    {
        var budget = limits.Bytes - uploads.Sum(upload => upload.File?.Data.LongLength ?? 0);
        if (uploads.Length > limits.Files || budget < 0)
        {
            throw limits.Exceeded();
        }
        var messages = new Dictionary<string, EmailItem>(StringComparer.Ordinal);
        var result = new List<EmailRules.Attachment>();
        foreach (var upload in uploads)
        {
            if (upload.File is { } sent)
            {
                result.Add(sent);
                continue;
            }
            var saved = upload.Saved!;
            var file =
                saved.AttachmentId != null ? await Stored(saved.AttachmentId, ct)
                : saved.FileId is { } id ? await Saved(id, limits, budget, ct)
                : await FromMessage(mailbox, saved.RemoteId!, saved.PartId!, limits, budget, messages, ct);
            budget -= file.Data.Length;
            if (budget < 0)
            {
                throw limits.Exceeded();
            }
            var name = saved.FileName ?? file.FileName;
            EmailRules.RequireAllowed(name);
            result.Add(
                saved.ContentType == null
                    ? file with
                    {
                        FileName = name,
                    }
                    : file with
                    {
                        FileName = name,
                        ContentType = saved.ContentType,
                        Text = false,
                    }
            );
        }
        return result.ToArray();
    }

    private async Task<EmailRules.Attachment> Stored(string id, CancellationToken ct)
    {
        // A file of a task or an event needs the permission to read the planner, and one of a question also the one for the
        // memory. An assistant that may only send must not get at them this way.
        if (!user.Allows(McpScopes.PlanningRead))
        {
            throw ApiErrorException.MissingScope(McpScopes.PlanningRead);
        }
        var file = await attachments.Read(
            id,
            user.Allows(McpScopes.MemoryRead) ? null : McpScopes.MemoryRead,
            ct
        );
        var name = EmailCompose.SafeName(file.Attachment.FileName);
        // A saved type is free text and may name a charset, which the message writes itself.
        var type = MediaTypeHeaderValue.TryParse(file.Attachment.ContentType, out var parsed) ? parsed : null;
        return new(
            name,
            EmailRules.StoredType(name, type?.MediaType),
            Convert.FromBase64String(file.ContentBase64),
            Text: "utf-8".Equals(type?.CharSet, StringComparison.OrdinalIgnoreCase)
        );
    }

    // A file of an email that is saved here. It is read from the mailbox that the email belongs to, or from what waits here
    // while the mailbox does not have the email yet.
    public async Task<EmailRules.Attachment> Saved(Guid id, Limits limits, long budget, CancellationToken ct)
    {
        await using var db = await store.Open(ct);
        var file = await db.Attachments.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct)
            ?? throw new ApiErrorException("email_file_missing", 404);
        var email = await db.Emails.AsNoTracking().SingleAsync(row => row.Id == file.MessageId, ct);
        if (file.PartId == null && email.ContentKey != null)
        {
            var waiting = await parcels.Open(await store.Key(ct), email, ct);
            return waiting.ElementAtOrDefault(file.Position)
                ?? throw new ApiErrorException("email_file_missing", 404);
        }
        if (email.ExternalId == null || email.MissingUtc != null)
        {
            throw new ApiErrorException("email_file_missing", 404);
        }
        var session = await mailboxes.Require(email.MailboxId, ct);
        return await FromMessage(
            session,
            email.ExternalId,
            file.PartId,
            limits,
            budget,
            [],
            ct,
            file.Position
        );
    }

    // The attachment IDs of a provider change between reads, so the stable part ID selects the file in a fresh read.
    public static async Task<EmailRules.Attachment> FromMessage(
        EmailSession mailbox,
        string id,
        string? partId,
        Limits limits,
        long budget,
        Dictionary<string, EmailItem> messages,
        CancellationToken ct,
        int position = 0
    )
    {
        var reader = mailbox.Use<IEmailReader>();
        if (!messages.TryGetValue(id, out var message))
        {
            message = await reader.Get(mailbox.Token, id, ct);
            messages[id] = message;
        }
        var parts = EmailProjection.AttachmentParts(message.Payload);
        // A draft that DayByDay wrote there has its files in the same order.
        var part = (
            partId == null
                ? parts.ElementAtOrDefault(position)
                : parts.FirstOrDefault(part => part.PartId == partId)
        ) ?? throw new ApiErrorException("email_file_missing", 404);
        return part.Body!.Size > budget
            ? throw limits.Exceeded()
            : await EmailCompose.File(reader, mailbox.Token, id, part, ct);
    }
}
