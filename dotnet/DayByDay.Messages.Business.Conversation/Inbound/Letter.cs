using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using DayByDay.Models.Messages.Constants;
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
    public ReplayRun? Replay { get; init; }
    public OpenAiModelDto? ReplyModel { get; set; }
    public Arrival Arrival => new(Receipt.Id, Replay);

    // Called under the user lock, after rechecking the proposed target and before any external effect.
    public bool Protected(PlannerItem? target, string? reason = null)
    {
        if (Replay?.Existing != true || (ReplayRules.Protected(Message) ?? reason) is not { } blocked)
        {
            return false;
        }
        Replay.Reply.Duplicate = blocked;
        Replay.Reply.End(MessageResults.Skipped, blocked, target);
        return true;
    }

    // The provider already answered it, as Twilio does with STOP.
    public bool Answered { get; init; }
}
