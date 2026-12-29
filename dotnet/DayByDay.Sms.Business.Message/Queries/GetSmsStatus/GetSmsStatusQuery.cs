using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Queries.GetSmsStatus;

public sealed record GetSmsStatusQuery : IRequest<SmsStatusDto>;
