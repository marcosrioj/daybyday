using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.RemoveSmsParticipant;

public sealed record RemoveSmsParticipantCommand(Guid Id) : IRequest<bool>;
