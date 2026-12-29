using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Queries.ListSmsThreads;

public sealed record ListSmsThreadsQuery(SmsThreadQueryDto Filter) : IRequest<SmsThreadPageDto>;
