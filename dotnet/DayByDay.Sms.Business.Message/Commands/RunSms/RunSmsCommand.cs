using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.RunSms;

// Does everything about text messages that is due for the current user. True when there was something.
public sealed record RunSmsCommand : IRequest<bool>;
