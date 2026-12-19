using DayByDay.Models.Mail.Dtos.Mail;
using MediatR;

namespace DayByDay.Mail.Business.Message.Queries.GetMailAttachment;

internal sealed record GetMailAttachmentQuery(string MessageId, string PartId)
    : IRequest<MailAttachmentContentDto>;
