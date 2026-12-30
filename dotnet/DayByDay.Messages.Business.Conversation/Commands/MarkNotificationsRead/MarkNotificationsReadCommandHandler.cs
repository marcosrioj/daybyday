using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.MarkNotificationsRead;

internal sealed class MarkNotificationsReadCommandHandler(MessageStore store, TimeProvider clock)
    : IRequestHandler<MarkNotificationsReadCommand, bool>
{
    private const int Most = 100;

    public async Task<bool> Handle(MarkNotificationsReadCommand command, CancellationToken ct)
    {
        var ids = command.Ids;
        if (ids.Length is 0 or > Most)
        {
            throw ApiErrorException.Rejected("invalid_message", "ids", $"Send 1 to {Most} IDs.");
        }
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        await db
            .Notifications.Where(row => row.ReadUtc == null && ids.Contains(row.Id))
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.ReadUtc, now), ct);
        return true;
    }
}
