using DayByDay.Mail.Business.Message.Sync;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.SyncMailbox;

// Reviews the mailbox of the user this scope acts for, up to the position in the notice.
internal sealed record SyncMailboxCommand(MailNotice Notice) : IRequest<bool>;
