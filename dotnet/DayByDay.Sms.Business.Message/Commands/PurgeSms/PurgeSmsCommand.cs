using MediatR;

namespace DayByDay.Sms.Business.Message.Commands.PurgeSms;

// Deletes what the current user no longer needs to keep.
internal sealed record PurgeSmsCommand : IRequest<bool>;
