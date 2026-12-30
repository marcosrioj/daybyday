using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.Projections;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Encryption;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Queries.GetMessageActivity;

// What became of the messages lately, for the page with the settings of OpenAI. It holds codes and no text.
internal sealed class GetMessageActivityQueryHandler(
    MessageStore store,
    MessageRights rights,
    EmailViews emails,
    TimeProvider clock
) : IRequestHandler<GetMessageActivityQuery, MessageActivityDto>
{
    private const int Days = 7;
    private const int MostFailures = 20;

    public async Task<MessageActivityDto> Handle(GetMessageActivityQuery query, CancellationToken ct)
    {
        var channels = rights.Channels(MessageRights.Read);
        var since = clock.GetUtcNow().AddDays(-Days);
        await using var db = await store.Open(ct);
        var steps = db
            .Outcomes.AsNoTracking()
            .Where(row => row.StartedUtc >= since && row.Stage != MessageStages.Intake)
            .Join(
                db.Messages.Where(message => channels.Contains(message.Channel)),
                row => row.MessageId,
                message => message.Id,
                (row, message) => new { row, message }
            );
        var counts = await steps
            .Select(pair => new
            {
                pair.message.Channel,
                Account = db
                    .Emails.Where(email => email.Id == pair.message.Id)
                    .Select(email => (Guid?)email.MailboxId)
                    .FirstOrDefault(),
                pair.row.Stage,
                pair.row.Status,
                pair.row.Actor,
            })
            .GroupBy(row => row)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToArrayAsync(ct);
        var failures = await steps
            .Where(pair => pair.row.Status == MessageResults.Failed)
            .OrderByDescending(pair => pair.row.StartedUtc)
            .Take(MostFailures)
            .Select(pair => new MessageActivityFailureDto(
                pair.message.Id,
                pair.message.ConversationId,
                pair.message.Channel,
                db.Emails.Where(email => email.Id == pair.message.Id)
                    .Select(email => (Guid?)email.MailboxId)
                    .FirstOrDefault(),
                pair.row.Stage,
                pair.row.Status,
                pair.row.Reason ?? "",
                null,
                pair.row.FinishedUtc ?? pair.row.StartedUtc
            ))
            .ToArrayAsync(ct);
        var former = channels.Contains(MessageChannels.Email) ? await Former(db, since, ct) : [];
        return new(
            Days,
            [
                .. counts
                    .Select(row => new MessageActivityCountDto(
                        row.Key.Channel,
                        row.Key.Account,
                        row.Key.Stage,
                        row.Key.Status,
                        row.Key.Actor,
                        row.Count
                    ))
                    .OrderBy(row => row.Channel, StringComparer.Ordinal)
                    .ThenBy(row => row.Stage, StringComparer.Ordinal)
                    .ThenByDescending(row => row.Count)
                    .ThenBy(row => row.Status, StringComparer.Ordinal),
            ],
            [.. failures.Concat(former).OrderByDescending(row => row.TimeUtc).Take(MostFailures)]
        );
    }

    // An email that failed before DayByDay kept messages is known by its ID in the mailbox and by nothing else.
    private async Task<MessageActivityFailureDto[]> Former(
        MessagesDbContext db,
        DateTimeOffset since,
        CancellationToken ct
    )
    {
        var rows = await db
            .Receipts.AsNoTracking()
            .Where(row =>
                row.Channel == MessageChannels.Email
                && row.Outcome == ReceiptEntry.Failed
                && row.FinishedUtc >= since
            )
            .OrderByDescending(row => row.FinishedUtc)
            .Take(MostFailures)
            .ToArrayAsync(ct);
        var mailboxes = await MessageAccounts.Mailboxes(
            db,
            [.. rows.Select(row => row.MailboxId).OfType<Guid>().Distinct()],
            ct
        );
        return
        [
            .. rows.Select(row => new MessageActivityFailureDto(
                null,
                null,
                row.Channel,
                row.MailboxId,
                MessageStages.Sorting,
                MessageResults.Failed,
                row.Reason ?? "",
                row.MailboxId is { } id ? emails.Link(mailboxes[id], row.ExternalId) : null,
                row.FinishedUtc!.Value
            )),
        ];
    }
}
