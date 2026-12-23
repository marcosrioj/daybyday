using DayByDay.Mail.Business.Message.Sync;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.ReviewMail;

// Reviews the new mail that a verified notification of any provider announces. A notice for a mailbox nobody connected is
// acknowledged without work.
internal sealed record ReviewMailCommand(MailNotice Notice) : IRequest<bool>;
