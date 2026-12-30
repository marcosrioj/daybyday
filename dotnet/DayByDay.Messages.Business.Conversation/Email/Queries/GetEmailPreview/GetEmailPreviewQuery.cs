using DayByDay.Models.Messages.Dtos.Email;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Email.Queries.GetEmailPreview;

internal sealed record GetEmailPreviewQuery(EmailSendRequestDto Request) : IRequest<EmailPreviewDto>;
