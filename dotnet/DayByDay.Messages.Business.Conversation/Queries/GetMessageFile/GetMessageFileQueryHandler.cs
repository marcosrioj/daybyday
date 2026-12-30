using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailAttachment;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Email;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.GetMessageFile;

internal sealed class GetMessageFileQueryHandler(MessageStore store, MessageRights rights, ISender sender)
    : IRequestHandler<GetMessageFileQuery, EmailAttachmentContentDto>
{
    public async Task<EmailAttachmentContentDto> Handle(GetMessageFileQuery query, CancellationToken ct)
    {
        rights.Require(MessageChannels.Email, MessageRights.Read);
        await using var db = await store.Open(ct);
        return await db.Attachments.AnyAsync(
            row => row.Id == query.FileId && row.MessageId == query.MessageId,
            ct
        )
            ? await sender.Send(new GetEmailAttachmentQuery(query.FileId, null, null, null), ct)
            : throw new ApiErrorException("email_file_missing", 404);
    }
}
