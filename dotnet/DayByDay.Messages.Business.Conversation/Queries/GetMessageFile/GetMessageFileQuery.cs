using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.GetMessageFile;

internal sealed record GetMessageFileQuery(Guid MessageId, Guid FileId) : IRequest<EmailAttachmentContentDto>;
