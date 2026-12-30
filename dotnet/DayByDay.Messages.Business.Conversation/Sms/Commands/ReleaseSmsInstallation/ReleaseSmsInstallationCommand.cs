using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.ReleaseSmsInstallation;

public sealed record ReleaseSmsInstallationCommand : IRequest<bool>;
