using DayByDay.Models.Messages.Dtos.Admin;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Queries.GetSmsAdmin;

public sealed record GetSmsAdminQuery : IRequest<SmsAdminDto>;
