using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;

namespace DayByDay.Messages.Business.Conversation.Email.Compose;

// The email that another one answers or passes on. Id is its message here, and Item what the mailbox has. One of the two can
// be missing: nobody saved it, or somebody deleted it.
internal sealed record EmailParent(
    Guid? Id,
    string? RemoteId,
    string? ThreadId,
    EmailContent Content,
    EmailItem? Item
);
