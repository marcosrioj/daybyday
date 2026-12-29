using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Queries.GetSmsItem;

public sealed record GetSmsItemQuery(string ItemKind, string ItemId) : IRequest<SmsItemDto>;
