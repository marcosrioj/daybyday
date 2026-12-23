using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Sync;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.SortMail;

// Decides whether one message of the inbox needs a task, an event or nothing, and creates it.
internal sealed record SortMailCommand(MailSession Access, string Id, MailState Settings)
    : IRequest<TriageResult>;
