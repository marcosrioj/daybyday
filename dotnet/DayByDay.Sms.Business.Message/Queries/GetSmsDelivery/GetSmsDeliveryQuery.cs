using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Queries.GetSmsDelivery;

public sealed record GetSmsDeliveryQuery(Guid MessageId) : IRequest<SmsDeliveryDto>;
