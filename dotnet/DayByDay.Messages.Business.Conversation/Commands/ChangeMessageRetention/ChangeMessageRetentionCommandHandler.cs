using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.Encryption;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.ChangeMessageRetention;

internal sealed class ChangeMessageRetentionCommandHandler(
    MessageStore store,
    SmsPolicy policy,
    MessageHistory history,
    TimeProvider clock
) : IRequestHandler<ChangeMessageRetentionCommand, bool>
{
    public async Task<bool> Handle(ChangeMessageRetentionCommand command, CancellationToken ct)
    {
        var (days, previous) = command.Request;
        if (days < 1 || days > policy.Keep.TotalDays)
        {
            throw ChoiceRules.Rejected("days", "Choose at least one day and at most the conversation limit.");
        }
        await using var db = await store.Open(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockUser(ct);
        var row = await db.Preferences.SingleOrDefaultAsync(row => row.Channel == "", ct);
        if ((row?.UnlinkedKeepDays ?? MessageRetention.DefaultDays) != previous)
        {
            throw ApiErrorException.Conflict;
        }
        var now = clock.GetUtcNow();
        if (row == null)
        {
            row = new()
            {
                Id = Guid.CreateVersion7(),
                UserId = db.UserScope,
                Channel = "",
                CreatedUtc = now,
            };
            db.Preferences.Add(row);
        }
        row.UnlinkedKeepDays = days;
        row.UpdatedUtc = now;
        row.Version++;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await history.Record(
            "messages_retention_update",
            "Days after sorting",
            previous.ToString(),
            days.ToString()
        );
        return true;
    }
}
