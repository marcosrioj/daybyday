using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.ListNotifications;

// The lines of the bell, the newest first.
internal sealed class ListNotificationsQueryHandler(
    MessageStore store,
    MessageRights rights,
    PlannerItems items
) : IRequestHandler<ListNotificationsQuery, MessageNotificationDto[]>
{
    private const int Most = 100;

    public async Task<MessageNotificationDto[]> Handle(ListNotificationsQuery query, CancellationToken ct)
    {
        var channels = rights.Channels(MessageRights.Read);
        await using var db = await store.Open(ct);
        var linked = ConversationLinks.Linked(db, db.Conversations);
        var rows = await db
            .Notifications.AsNoTracking()
            .Where(row =>
                row.Kind == NotificationEntry.Record
                || db.Messages.Any(message =>
                    message.Id == row.MessageId && linked.Any(thread => thread.Id == message.ConversationId)
                )
            )
            .OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.Id)
            .Take(Most)
            .ToArrayAsync(ct);
        if (rows.Length == 0)
        {
            return [];
        }
        var ids = rows.Select(row => row.MessageId).OfType<Guid>().ToArray();
        var messages = await db
            .Messages.AsNoTracking()
            .Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, ct);
        var key = await store.FindKey(ct);
        var titles = await items.Titles(
            rows.Where(row => row.ItemId != null).Select(row => (row.ItemKind!, row.ItemId!)),
            ct
        );
        return
        [
            .. rows.Select(row =>
                {
                    var message = row.MessageId is { } id ? messages.GetValueOrDefault(id) : null;
                    var record =
                        row.ItemId == null ? null : titles.GetValueOrDefault((row.ItemKind!, row.ItemId));
                    return new MessageNotificationDto(
                        row.Id,
                        row.MessageId,
                        message?.ConversationId,
                        // Before messages were saved, only email made notifications.
                        message?.Channel
                            ?? MessageChannels.Email,
                        row.Kind,
                        row.ItemKind,
                        row.ItemId,
                        row.ListId,
                        record?.Title ?? Offered(key, message),
                        row.CreatedUtc,
                        row.ReadUtc != null
                    );
                })
                .Where(row => channels.Contains(row.Channel)),
        ];
    }

    private static string? Offered(UserKey? key, MessageEntry? message) =>
        key != null && message?.Effect == MessageEntry.Offered
            ? MessageViews.Offer(key, message)?.Title
            : null;
}
