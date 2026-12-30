using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;

namespace DayByDay.Messages.Business.Conversation.Reminders;

// Takes the reminder of a task or an event to the user. When it is time is the same on every channel, and this is what differs.
internal interface IReminderChannel
{
    // One of MessageChannels.
    string Id { get; }

    // The way to the user now, or the reason why there is none.
    Task<(ReminderWay? Way, string? Problem)> Find(MessagesDbContext db, Guid? mailbox, CancellationToken ct);

    // What the user has to do before they can ask for a reminder on this channel, or null. It is a code for a page.
    Task<string?> Missing(MessagesDbContext db, CancellationToken ct);

    // The way for something that the user asks for now. It throws what they have to do first.
    Task<ReminderWay> Require(MessagesDbContext db, Guid? mailbox, CancellationToken ct);

    // What keeps a reminder that is due from being written. It is looked at again until the reminder is of no use any more.
    Task<string?> Problem(MessagesDbContext db, ReminderWay way, CancellationToken ct);

    // Writes the message with the order to send it. Order names it, so that it goes out once.
    Task<MessageEntry> Write(
        MessagesDbContext db,
        ReminderWay way,
        PlannerItem item,
        ReminderRules.Plan plan,
        string order,
        CancellationToken ct
    );
}
