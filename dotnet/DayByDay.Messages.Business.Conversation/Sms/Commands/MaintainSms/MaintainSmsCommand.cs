using MediatR;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.MaintainSms;

// Work that belongs to no user: the identity of the installation, messages that never arrived here, the rent of the
// numbers and old rows without a user.
public sealed record MaintainSmsCommand : IRequest<bool>;
