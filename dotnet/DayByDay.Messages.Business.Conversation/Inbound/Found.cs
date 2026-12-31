using DayByDay.Messages.Business.Conversation.BusinessRules;

namespace DayByDay.Messages.Business.Conversation.Inbound;

// What a message can be about. User says that the user wrote it. Commands is whether the user agreed that such a message does
// something. Allows is what OpenAI may do with it. The newest matter comes first.
internal sealed record Found(
    bool User,
    bool Commands,
    PreferenceRules.Effective Allows,
    TimeZoneInfo Zone,
    IReadOnlyList<MatterRules.Matter> Matters,
    bool Verified = true
);
