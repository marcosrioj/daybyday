using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Compose;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailAttachment;

// The file goes to the caller only. It stays in the mailbox and is not saved here.
internal sealed class GetEmailAttachmentQueryHandler(
    MessageRights rights,
    Mailboxes mailboxes,
    EmailFiles files
) : IRequestHandler<GetEmailAttachmentQuery, EmailAttachmentContentDto>
{
    // The bytes that one answer may hold, and more than any mailbox gives for one file.
    private static readonly EmailFiles.Limits Bounds = new(
        1,
        EmailLimits.MaxReadBytes,
        "A file can be read up to 10 MiB."
    );

    public async Task<EmailAttachmentContentDto> Handle(GetEmailAttachmentQuery query, CancellationToken ct)
    {
        rights.Require(MessageChannels.Email, MessageRights.Read);
        EmailRules.Attachment file;
        if (query.FileId is { } id)
        {
            file = await files.Saved(id, Bounds, EmailLimits.MaxReadBytes, ct);
        }
        else
        {
            var name = MailboxRules.RemoteId(query.RemoteId);
            var part = MailboxRules.Part(query.PartId);
            var session = await mailboxes.Require(query.AccountId, ct);
            file = await EmailFiles.FromMessage(
                session,
                name,
                part,
                Bounds,
                EmailLimits.MaxReadBytes,
                [],
                ct
            );
        }
        if (file.Data.Length > EmailLimits.MaxReadBytes)
        {
            throw Bounds.Exceeded();
        }
        var (text, base64) = EmailProjection.Encode(file.ContentType, file.Data);
        return new(file.FileName, file.ContentType, file.Data.Length, text, base64);
    }
}
