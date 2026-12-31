using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Messages.Business.Conversation.Inbound;

// The same steps decide for every channel what a message means and what it does. This is what those steps ask of one channel:
// who wrote a message, what it can be about, and how something goes back. A new channel implements this and nothing of the
// steps. A provider of a channel implements less: only how its messages come and go.
internal interface IMessageChannel
{
    // One of MessageChannels.
    string Id { get; }

    // Whether an admin allows replies of the user to do something on this channel.
    bool ActionsOn { get; }

    // Whether so much arrives that only what does something is worth an entry in the activity of the user.
    bool Frequent { get; }

    // What needs the network happens here, before anything is locked. Null once the message is not at the provider any more.
    Task Prepare(MessagesDbContext db, ReceiptEntry receipt, CancellationToken ct);

    // Saves the message of a receipt. Null when a rule of the channel ends it here, and then it finishes the receipt itself.
    // The caller holds the lock of the user and saves.
    Task<Letter?> Take(
        MessagesDbContext db,
        ReceiptEntry receipt,
        UserKey key,
        CancellationToken ct,
        ReplayRun? replay
    );

    // Re-check the original route when opening a saved arrival, including after a model response.
    Task<string?> ReplayProblem(MessagesDbContext db, ReplayRun run, CancellationToken ct);

    // The saved message again, for a step after the first one.
    Task<Letter> Open(
        MessagesDbContext db,
        ReceiptEntry receipt,
        MessageEntry message,
        UserKey key,
        CancellationToken ct
    );

    Task<Found> Find(MessagesDbContext db, Letter letter, CancellationToken ct);

    // What the user lets OpenAI do with this message, as they have it now.
    Task<PreferenceRules.Effective> Choices(MessagesDbContext db, Letter letter, CancellationToken ct);

    // The account that lets a message of the user do something now, or the reason why nothing does.
    Task<(Access? Access, string? Problem)> Allowed(
        MessagesDbContext db,
        Letter letter,
        CancellationToken ct
    );

    // The conversation of a person's message that answers none of the others, with the person, who joins the list when they
    // are new. Or the reason why there is none.
    Task<(ConversationEntry? Thread, ParticipantEntry? Participant, string? Problem)> Begin(
        MessagesDbContext db,
        Letter letter,
        CancellationToken ct
    );

    // Where a message of the user is kept that answers nothing.
    Task<ConversationEntry> Notes(MessagesDbContext db, Letter letter, Access access, CancellationToken ct);

    // Whether the user waits for a message of this person, so that it is worth a review and a word on their phone.
    Task<bool> Expected(MessagesDbContext db, Letter letter, ConversationEntry? thread, CancellationToken ct);

    // Tells the user on their phone that a person wrote, when they asked for that.
    Task Announce(
        MessagesDbContext db,
        Letter letter,
        ConversationEntry thread,
        ParticipantEntry participant,
        bool confirmed,
        CancellationToken ct
    );

    // Answers a message of the user where they wrote it. Words gets whether they still have to learn how to stop, and
    // whether titles and names may be in it.
    Task Answer(
        MessagesDbContext db,
        UserKey key,
        Guid receipt,
        ConversationEntry? thread,
        Func<bool, bool, string> words,
        CancellationToken ct
    );

    // Sends the user's words to the person of a conversation. When something keeps them from going out, they wait there as a
    // draft and the reason comes back.
    Task<string?> Relay(
        MessagesDbContext db,
        Letter letter,
        Access access,
        ConversationEntry thread,
        PlannerItem? item,
        ParticipantEntry participant,
        string words,
        CancellationToken ct
    );

    // How a reminder of this channel reads its times, or null when the channel has none.
    ReminderRules.Settings? Reminder(Access access, ReminderEntry reminder);

    // What OpenAI may do with a message in the planner, or the reason why it never gets this one.
    Task<(SortJob? Job, string? Problem)> Sort(
        MessagesDbContext db,
        MessageEntry message,
        UserKey key,
        CancellationToken ct
    );

    // The question to OpenAI about it, and how its answer is read.
    OpenAiPrompt SortPrompt(
        SortJob job,
        IReadOnlyList<PlannerItem> entries,
        IReadOnlySet<(string Kind, string Id)> own,
        IReadOnlyList<MatterRules.Line> said,
        DateTimeOffset sent
    );

    SortingRules.Decision ParseSort(string answer, int entries, DateOnly today);

    // The description of a record that is made from it.
    string Describe(SortJob job, SortingRules.Decision decision);

    // A record that the planner already has for the same thing, as only this channel can tell, or null.
    Task<PlannerItem?> Repeated(SortJob job, SortingRules.Decision decision, CancellationToken ct);
}
