using System.Net.Http.Headers;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Mail.Business.Message.Compose;

// Read the files that a message names instead of carrying: those of a task, event or question in DayByDay and those of
// another message. Everything is read before anything is sent, so a file that is missing or too large sends nothing.
internal sealed class MailFiles(IAttachmentService attachments, IVariables variables)
{
    // The most files of one message and the most bytes they hold together.
    public sealed record Limits(int Files, long Bytes)
    {
        public ApiErrorException Exceeded() => MailRules.TooLarge(Files, Bytes);
    }

    // What the admin allows now.
    public Limits Current =>
        new(variables.Count(Variables.MailFiles), variables.Count(Variables.MailFilesMib) * 1024L * 1024);

    // The files in the order of the request. missingScope is the permission that a file of a question needs and the
    // caller does not hold.
    public async Task<MailRules.Attachment[]> Read(
        MailSession mailbox,
        MailRules.Upload[] uploads,
        Limits limits,
        string? missingScope,
        CancellationToken ct
    )
    {
        var budget = limits.Bytes - uploads.Sum(upload => upload.File?.Data.LongLength ?? 0);
        if (uploads.Length > limits.Files || budget < 0)
        {
            throw limits.Exceeded();
        }
        var messages = new Dictionary<string, MailItem>(StringComparer.Ordinal);
        var result = new List<MailRules.Attachment>();
        foreach (var upload in uploads)
        {
            if (upload.File is { } sent)
            {
                result.Add(sent);
                continue;
            }
            var saved = upload.Saved!;
            var file =
                saved.AttachmentId != null
                    ? await Stored(saved.AttachmentId, missingScope, ct)
                    : await FromMessage(mailbox, saved, limits, budget, messages, ct);
            budget -= file.Data.Length;
            if (budget < 0)
            {
                throw limits.Exceeded();
            }
            var name = saved.FileName ?? file.FileName;
            MailRules.RequireAllowed(name);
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

    private async Task<MailRules.Attachment> Stored(string id, string? missingScope, CancellationToken ct)
    {
        var file = await attachments.Read(id, missingScope, ct);
        var name = MailCompose.SafeName(file.Attachment.FileName);
        // A saved type is free text and may name a charset, which the message writes itself.
        var type = MediaTypeHeaderValue.TryParse(file.Attachment.ContentType, out var parsed) ? parsed : null;
        return new(
            name,
            MailRules.StoredType(name, type?.MediaType),
            Convert.FromBase64String(file.ContentBase64),
            Text: "utf-8".Equals(type?.CharSet, StringComparison.OrdinalIgnoreCase)
        );
    }

    // The attachment IDs of a provider change between reads, so the stable part ID selects the file in a fresh read.
    private static async Task<MailRules.Attachment> FromMessage(
        MailSession mailbox,
        MailRules.SavedFile saved,
        Limits limits,
        long budget,
        Dictionary<string, MailItem> messages,
        CancellationToken ct
    )
    {
        var id = saved.MessageId!;
        if (!messages.TryGetValue(id, out var message))
        {
            message = await mailbox.Provider.Get(mailbox.Token, id, ct);
            messages[id] = message;
        }
        var part = MailProjection
            .AttachmentParts(message.Payload)
            .FirstOrDefault(part => part.PartId == saved.PartId)
            ?? throw new ApiErrorException("mail_missing", 404);
        return part.Body!.Size > budget
            ? throw limits.Exceeded()
            : await MailCompose.File(mailbox.Provider, mailbox.Token, id, part, ct);
    }
}
