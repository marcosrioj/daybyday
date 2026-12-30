using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Common.Persistence.Encryption;

namespace DayByDay.Messages.Business.Conversation.Email.Receive;

// What an email says, read from its mailbox or from what is saved here. From is the bare address of the writer, or null when the
// header holds none or several. Answers are the IDs of the messages that it answers, the nearest one first. Reference is the
// ID here of a message that DayByDay sent.
internal sealed record EmailContent(
    EmailHeaders Headers,
    string Text,
    bool Shortened,
    string Nature,
    bool Verified,
    string? From,
    string Name,
    string[] Answers,
    Guid? Reference,
    DateTimeOffset? Utc,
    EmailPart[] Files,
    IReadOnlySet<string> Labels
)
{
    // A server says that it still tries to deliver a message.
    public bool Delayed { get; init; }

    // The date as its header writes it, or null for a copy that was saved here.
    public string? Date { get; init; }

    // What the message calls its recipients and those who get an answer to it, by address.
    public IReadOnlyDictionary<string, string> Names { get; init; } = new Dictionary<string, string>();

    public bool Has(string label) => Labels.Contains(label);
}
