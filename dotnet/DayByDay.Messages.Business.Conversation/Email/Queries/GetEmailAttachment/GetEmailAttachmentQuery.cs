using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailAttachment;

// A file of a saved email by its own ID, or a part of a message that only the mailbox has.
internal sealed record GetEmailAttachmentQuery(
    Guid? FileId,
    string? RemoteId,
    string? PartId,
    Guid? AccountId
) : IRequest<EmailAttachmentContentDto>;
