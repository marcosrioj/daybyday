using DayByDay.Models.Messages.Dtos.Sms;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Queries.GetSmsStatus;

public sealed record GetSmsStatusQuery : IRequest<SmsStatusDto>;
