using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.CreateSmsDraft;

public sealed record CreateSmsDraftCommand(SmsDraftRequestDto Request) : IRequest<SmsDraftResultDto>;
