using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.CatchUpSms;

// Takes the messages that the provider received and that never arrived here, above all opt-outs.
internal sealed record CatchUpSmsCommand : IRequest<bool>;
