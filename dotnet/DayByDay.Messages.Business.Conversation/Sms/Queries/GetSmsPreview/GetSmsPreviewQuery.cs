using DayByDay.Models.Messages.Dtos.Sms;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Queries.GetSmsPreview;

internal sealed record GetSmsPreviewQuery(SmsPreviewRequestDto Request) : IRequest<SmsPreviewResultDto>;
