using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.UpdateSmsDraft;

public sealed record UpdateSmsDraftCommand(Guid Id, SmsDraftUpdateRequestDto Request)
    : IRequest<SmsDraftResultDto>;
