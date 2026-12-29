using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Queries.GetSmsPreview;

public sealed record GetSmsPreviewQuery(SmsPreviewRequestDto Request) : IRequest<SmsPreviewResultDto>;
