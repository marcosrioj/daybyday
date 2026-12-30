using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Common.Persistence.Encryption;

namespace DayByDay.Messages.Business.Conversation.Email.Compose;

// One email that the user or an assistant wrote, before it is saved. Own is what they wrote, and Text also holds what is
// quoted or forwarded below it. ThreadId is the thread in the mailbox that it goes on with.
internal sealed record EmailLetter(
    string Kind,
    EmailHeaders Headers,
    string Own,
    string Text,
    EmailRules.Attachment[] Files,
    EmailParent? Parent,
    string? ThreadId
)
{
    // The files of a draft that the mailbox holds. They stay there until something needs them.
    public EmailPart[] Held { get; init; } = [];

    public bool Quotes => Text.Length > Own.Length;
}
