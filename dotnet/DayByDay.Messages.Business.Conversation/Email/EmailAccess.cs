using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Common.Persistence.Entities;

namespace DayByDay.Messages.Business.Conversation.Email;

// The user's own mailbox, connected with the address that the message was sent from.
internal sealed record EmailAccess(MailboxEntry Mailbox, TimeZoneInfo Zone) : Access(Zone);
