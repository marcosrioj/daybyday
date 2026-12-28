using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.BusinessRules;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Projections;
using DayByDay.Models.Mail.Constants;
using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.GetMailAttachment;

// Gmail changes attachment IDs between reads, so the stable part ID selects the file in a fresh read.
// File content is returned to the caller only. DayByDay never stores it.
internal sealed class GetMailAttachmentQueryHandler(Mailboxes mailboxes)
    : IRequestHandler<GetMailAttachmentQuery, MailAttachmentContentDto>
{
    public async Task<MailAttachmentContentDto> Handle(GetMailAttachmentQuery query, CancellationToken ct)
    {
        var id = MailboxRules.MessageId(query.MessageId);
        var partId = MailboxRules.Part(query.PartId);
        var access = await mailboxes.Require(ct);
        var message = await access.Provider.Get(access.Token, id, ct);
        var part = MailProjection
            .AttachmentParts(message.Payload)
            .FirstOrDefault(part => part.PartId == partId)
            ?? throw new ApiErrorException("mail_missing", 404);
        if (part.Body!.Size > MailLimits.MaxReadBytes)
        {
            throw MailRules.TooLarge("A file can be read up to 10 MiB.");
        }
        var data = await MailProjection.Content(access.Provider, access.Token, id, part, ct);
        if (data.Length > MailLimits.MaxReadBytes)
        {
            throw MailRules.TooLarge("A file can be read up to 10 MiB.");
        }
        var type = MailProjection.ContentType(part);
        var (text, base64) = MailProjection.Encode(type, data);
        return new MailAttachmentContentDto(
            id,
            partId,
            MailCompose.Line(part.Filename) ?? "attachment",
            type,
            data.Length,
            text,
            base64
        );
    }
}
