using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Reminders;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.GetRecordMessages;

// The reminders of one task, event or occurrence, and what keeps the user from asking for one.
internal sealed class GetRecordMessagesQueryHandler(
    MessageStore store,
    MessageRights rights,
    PlannerItems items,
    ReminderChannelSet channels
) : IRequestHandler<GetRecordMessagesQuery, MessageRecordDto>
{
    public async Task<MessageRecordDto> Handle(GetRecordMessagesQuery query, CancellationToken ct)
    {
        var readable = rights.Channels(MessageRights.Read);
        var item = await items.Get(query.ItemKind, query.ItemId, ct);
        await using var db = await store.Open(ct);
        var ready = await store.FindKey(ct) != null;
        return new(
            item.Kind,
            item.Id,
            item.Title,
            item.StartUtc,
            item.Date,
            await Problem(db, MessageChannels.Sms, ready, item, ct),
            await Problem(db, MessageChannels.Email, ready, item, ct),
            await Reminders(db, readable, item, ct)
        );
    }

    // Why the user cannot turn on a reminder for it on this channel now, or null.
    private async Task<string?> Problem(
        MessagesDbContext db,
        string channel,
        bool ready,
        PlannerItem item,
        CancellationToken ct
    ) =>
        await channels.Of(channel).Missing(db, ct)
        ?? (
            !ready ? "no_key"
            : item.Series ? "choose_occurrence"
            : item.Completed ? "completed"
            : !ReminderRules.HasTime(item) ? "no_time"
            : null
        );

    private async Task<MessageReminderDto[]> Reminders(
        MessagesDbContext db,
        string[] readable,
        PlannerItem item,
        CancellationToken ct
    )
    {
        var rows = await db
            .Reminders.AsNoTracking()
            .Where(row =>
                row.ItemKind == item.Kind
                && row.ItemId == item.Id
                && row.State == ReminderEntry.Active
                && readable.Contains(row.Channel)
            )
            .OrderBy(row => row.CreatedUtc)
            .ToArrayAsync(ct);
        var found = new List<MessageReminderDto>();
        foreach (var row in rows)
        {
            var (way, _) = await channels.Of(row.Channel).Find(db, row.MailboxId, ct);
            var state = await db
                .Messages.Where(message => message.Id == row.MessageId)
                .Select(message => message.State)
                .SingleOrDefaultAsync(ct);
            found.Add(
                new(
                    row.Id,
                    row.Channel,
                    row.MailboxId,
                    row.ItemKind,
                    row.ItemId,
                    item.Title,
                    row.LeadMinutes ?? way?.Usual.Lead ?? 0,
                    row.LeadMinutes != null,
                    row.DueUtc,
                    row.SnoozedUtc,
                    row.Reason,
                    state
                )
            );
        }
        return [.. found];
    }
}
