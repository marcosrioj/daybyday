using DayByDay.Models.Sms.Dtos.Admin;
using MediatR;

namespace DayByDay.Sms.Business.Message.Queries.GetSmsAdmin;

public sealed record GetSmsAdminQuery : IRequest<SmsAdminDto>;
