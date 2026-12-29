using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Queries.GetSmsDraft;

public sealed record GetSmsDraftQuery(Guid Id) : IRequest<SmsDraftDto>;
