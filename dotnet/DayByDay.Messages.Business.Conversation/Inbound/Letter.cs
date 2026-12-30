using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Inbound;

// One message that arrived, with the row that keeps it and what it says. Text is what its writer wrote now, without what is
// quoted below it. Owner says that the message certainly comes from the user. Participant is the person who wrote it, when
// they are on the list of people already, and From is their address.
internal sealed record Letter(
    ReceiptEntry Receipt,
    MessageEntry Message,
    UserKey Key,
    string Text,
    int Files,
    bool Owner,
    ParticipantEntry? Participant,
    string? From
)
{
    // The provider already answered it, as Twilio does with STOP.
    public bool Answered { get; init; }
}
