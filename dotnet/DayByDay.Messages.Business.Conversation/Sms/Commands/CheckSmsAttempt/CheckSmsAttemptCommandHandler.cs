using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Commands.RecordSmsReport;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Business.Conversation.Sms.Provider;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Sms.Commands.CheckSmsAttempt;

// A message whose answer was lost is looked for at the provider by its number, phone, time and exact text. When it is not
// there, or when more than one fits, the outcome stays unknown. It is never sent again, because that could be the second
// one that the person gets.
internal sealed class CheckSmsAttemptCommandHandler(
    SmsStore store,
    SmsProviders providers,
    ISender sender,
    TimeProvider clock
) : IRequestHandler<CheckSmsAttemptCommand, bool>
{
    public async Task<bool> Handle(CheckSmsAttemptCommand command, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await store.Open(ct);
        var attempt = await db
            .Attempts.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == command.AttemptId && row.NextCheckUtc <= now, ct);
        if (attempt == null)
        {
            return false;
        }
        // Only one worker looks, and the next look is planned before the provider is asked.
        var next = now + RetryRules.NextCheck(attempt.Checks + 1, attempt.Provider == LineEntry.Simulated);
        var mine =
            await db
                .Attempts.Where(row => row.Id == attempt.Id && row.Checks == attempt.Checks)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(row => row.Checks, row => row.Checks + 1)
                            .SetProperty(row => row.NextCheckUtc, next),
                    ct
                ) == 1;
        if (!mine)
        {
            return false;
        }
        if (attempt.Status == AttemptEntry.Created)
        {
            // The process ended between saving the attempt and saving its answer.
            await MessageAttempts.Lose(db, attempt.Id, attempt.DispatchId, next, now, ct);
        }
        if (providers.Named(attempt.Provider) is not { } provider || provider.Account != attempt.Account)
        {
            return false;
        }
        var report =
            attempt.ExternalId != null
                ? await provider.Fetch(attempt.ExternalId)
                : await Find(db, provider, attempt, ct);
        return report != null
            && await sender.Send(new RecordSmsReportCommand(attempt.Id, report, TransitionEntry.Check), ct);
    }

    private async Task<SmsReport?> Find(
        MessagesDbContext db,
        ISmsProvider provider,
        AttemptEntry attempt,
        CancellationToken ct
    )
    {
        var key = await store.Key(ct);
        var order = await db.Dispatches.AsNoTracking().SingleAsync(row => row.Id == attempt.DispatchId, ct);
        var body = await db
            .Messages.Where(row => row.Id == attempt.DispatchId)
            .Select(row => row.Body)
            .SingleAsync(ct);
        var line = await db
            .Assignments.Where(row => row.Id == order.AssignmentId)
            .Join(db.Lines, row => row.LineId, item => item.Id, (row, item) => item)
            .AsNoTracking()
            .SingleAsync(ct);
        var found = await provider.Find(
            new(
                line.Phone,
                line.ServiceSid,
                key.OpenRecipient(order.Id, order.Recipient),
                key.OpenBody(order.Id, body),
                attempt.Reference,
                TimeSpan.Zero
            ),
            // The clock of the provider can differ a little.
            attempt.CreatedUtc.AddMinutes(-5)
        );
        var ids = found.Select(item => item.MessageId).ToArray();
        // Every user's attempts count, so that a message of another one is never taken for this one.
        var taken = await db
            .Attempts.IgnoreQueryFilters()
            .Where(row =>
                row.Provider == attempt.Provider
                && row.Account == attempt.Account
                && row.ExternalId != null
                && ids.Contains(row.ExternalId)
            )
            .Select(row => row.ExternalId)
            .ToArrayAsync(ct);
        var free = found.Where(item => !taken.Contains(item.MessageId)).ToArray();
        return free.Length == 1 ? free[0] : null;
    }
}
