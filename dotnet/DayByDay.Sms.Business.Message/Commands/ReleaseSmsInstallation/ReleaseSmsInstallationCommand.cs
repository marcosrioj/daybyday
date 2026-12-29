using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.ReleaseSmsInstallation;

public sealed record ReleaseSmsInstallationCommand : IRequest<bool>;
