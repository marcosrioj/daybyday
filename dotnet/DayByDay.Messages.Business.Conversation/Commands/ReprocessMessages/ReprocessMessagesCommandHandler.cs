using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Commands.ApplyReceipt;
using DayByDay.Messages.Business.Conversation.Email.Mailbox;
using DayByDay.Messages.Business.Conversation.Email.Receive;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Business.Conversation.Persistence;
using DayByDay.Messages.Business.Conversation.Projections;
using DayByDay.Messages.Business.Conversation.Recording;
using DayByDay.Messages.Business.Conversation.Rights;
using DayByDay.Messages.Business.Conversation.Sms.Persistence;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Commands.ReprocessMessages;

// Selecting receipts is the only extra orchestration. Each one goes to the same entry point as the worker.
// Never advance the feed, run unrelated orders or reconstruct an inbound message from client-supplied text.
internal sealed class ReprocessMessagesCommandHandler(
    SmsStore store,
    Mailboxes mailboxes,
    MessageRights rights,
    MessagePreferences preferences,
    MessageHistory history,
    ISender sender,
    TimeProvider clock
) : IRequestHandler<ReprocessMessagesCommand, MessageReplayReport>
{
    private sealed record Page(string Provider, ReplayRun[] Rows, string? Next);

    public async Task<MessageReplayReport> Handle(ReprocessMessagesCommand command, CancellationToken ct)
    {
        var request = command.Request;
        ReplayRules.Validate(request);
        rights.RequireReplay(request.Channel);
        await store.Key(ct);
        await using var db = await store.Open(ct);
        var page = await Select(db, request, ct);
        var results =
            page.Rows.Length == 0
                ? []
                : await Batch.Each<ReplayRun, MessageReplayResult>(
                    page.Rows,
                    (_, run) => Execute(db, request, page.Provider, run!, ct),
                    (_, run, _) => run!.Report(null, "interrupted")
                );
        var stages = results.SelectMany(result => result.Stages).ToArray();
        var report = new MessageReplayReport(
            request.AccountId,
            request.Channel,
            page.Provider,
            null,
            results.Length,
            results.Count(result => result.Stages.Any(stage => stage.Status == MessageResults.Failed)),
            results.Count(result => result.Stages[0].Status == MessageResults.Skipped),
            stages.Count(stage => stage.ModelCalled),
            stages.Count(stage => stage.Performed),
            stages.Count(stage => stage is { Performed: true, Status: MessageResults.Created }),
            results.Count(result => result.NeedsReview),
            page.Next,
            results
        );
        await history.Record(
            "messages_reprocess",
            "Messages",
            null,
            $"{report.Selected} selected, {report.ModelCalls} model calls, {report.Actions} actions, {report.Failed} failures"
        );
        return report;
    }

    private async Task<Page> Select(
        MessagesDbContext db,
        MessageReplayRequestDto request,
        CancellationToken ct
    )
    {
        var account = request.AccountId;
        var limit = request.Limit ?? MessageLimits.DefaultReplay;
        ReplayRun[] Local(IEnumerable<Guid> ids) =>
            [.. ids.Select(id => new ReplayRun(clock, account, id, null))];
        ReplayRun[] Remote(IEnumerable<string> ids) =>
            [.. ids.Select(id => new ReplayRun(clock, account, null, id))];

        if (request.Channel == MessageChannels.Email)
        {
            var mailbox = mailboxes.Choose(account);
            mailbox.Need<IEmailReader>();
            mailbox.Need<IEmailFeed>();
            var provider = mailbox.Provider.Id;
            if (request.MessageIds != null)
            {
                return new(provider, Local(request.MessageIds), null);
            }
            if (request.RemoteIds != null)
            {
                return new(provider, Remote(request.RemoteIds), null);
            }
            var session = await mailboxes.Require(account, ct);
            var reader = session.Use<IEmailReader>();
            var page = await reader.List(
                session.Token,
                reader.Query(new(Received: true)),
                [],
                false,
                request.PageToken,
                limit,
                ct
            );
            return new(provider, Remote(page.Ids.Distinct().Take(limit)), page.Next);
        }

        var phone = await store.Phone(db, ct);
        var route = await store.Current(db, ct);
        if (phone == null || phone.Id != account || route == null)
        {
            throw new ApiErrorException("message_account_missing", 404);
        }
        if (request.MessageIds != null)
        {
            return new(phone.Provider, Local(request.MessageIds), null);
        }
        var messages = db
            .Messages.AsNoTracking()
            .Where(message =>
                message.Channel == MessageChannels.Sms
                && message.Direction == MessageEntry.In
                && message.CreatedUtc >= phone.VerifiedUtc
                && db.Receipts.Any(receipt =>
                    receipt.Id == message.ReceiptId
                    && receipt.AssignmentId == route.Assignment.Id
                    && receipt.Provider == phone.Provider
                )
            );
        if (request.PageToken is { } token)
        {
            if (
                !Guid.TryParseExact(token, "N", out var cursor)
                || await messages.SingleOrDefaultAsync(row => row.Id == cursor, ct) is not { } last
            )
            {
                throw ReplayRules.Invalid("pageToken", "Use the nextPageToken for this account.");
            }
            messages = messages.Where(row =>
                row.CreatedUtc < last.CreatedUtc || row.CreatedUtc == last.CreatedUtc && row.Id < last.Id
            );
        }
        var ids = await messages
            .OrderByDescending(row => row.CreatedUtc)
            .ThenByDescending(row => row.Id)
            .Select(row => row.Id)
            .Take(limit + 1)
            .ToArrayAsync(ct);
        return new(
            phone.Provider,
            Local(ids.Take(limit)),
            ids.Length > limit ? ids[limit - 1].ToString("N") : null
        );
    }

    private async Task<MessageReplayResult> Execute(
        MessagesDbContext db,
        MessageReplayRequestDto request,
        string provider,
        ReplayRun run,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        db.ChangeTracker.Clear();
        run.Intake.Start();
        string? failure = null;
        try
        {
            var problem =
                request.Channel == MessageChannels.Email
                    ? await Email(db, provider, run, ct)
                    : await Sms(db, provider, run, ct);
            if (problem != null)
            {
                run.Skip(problem);
                return run.Report(null);
            }
            var receipt = run.Receipt!;
            var saved = run.NewReceipt
                ? await db
                    .Messages.AsNoTracking()
                    .SingleOrDefaultAsync(
                        row =>
                            db.Emails.Any(email =>
                                email.Id == row.Id
                                && email.MailboxId == run.AccountId
                                && email.ExternalId == run.RemoteId
                            ),
                        ct
                    )
                : await db
                    .Messages.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.ReceiptId == receipt.Id, ct);
            if (saved != null)
            {
                run.MessageId = saved.Id;
                run.Existing = true;
                run.Previous =
                [
                    .. (
                        await db
                            .Outcomes.AsNoTracking()
                            .Where(row => row.MessageId == saved.Id)
                            .OrderBy(row => row.StartedUtc)
                            .ThenBy(row => row.Stage)
                            .ToListAsync(ct)
                    ).Select(MessageViews.Outcome),
                ];
            }
            // Never compete with an arrival already claimed by the worker or retry an unfinished, possibly paid request.
            if (
                !run.NewReceipt
                && (receipt.State == ReceiptEntry.Waiting || run.Previous.Any(row => row.FinishedUtc == null))
            )
            {
                run.Skip("in_progress");
            }
            else if (await db.Installations.AnyAsync(row => row.HeldUtc != null, ct))
            {
                run.Skip("held");
            }
            else
            {
                await sender.Send(new ApplyReceiptCommand(receipt.Id, run), ct);
            }
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            failure = error is ApiErrorException known ? known.Message : "interrupted";
        }
        var current =
            run.Receipt == null ? null
            : run.Existing
                ? await db.Messages.AsNoTracking().SingleOrDefaultAsync(row => row.Id == run.MessageId, ct)
            : await db
                .Messages.AsNoTracking()
                .SingleOrDefaultAsync(row => row.ReceiptId == run.Receipt.Id, ct);
        run.MessageId ??= current?.Id;
        return run.Report(current, failure);
    }

    private async Task<string?> Email(
        MessagesDbContext db,
        string provider,
        ReplayRun run,
        CancellationToken ct
    )
    {
        if (run.MessageId is { } id)
        {
            run.RemoteId = await db
                .Emails.Where(row => row.Id == id && row.MailboxId == run.AccountId)
                .Select(row => row.ExternalId)
                .SingleOrDefaultAsync(ct);
            if (run.RemoteId == null)
            {
                return "missing";
            }
        }
        if (!EmailIds.Valid(run.RemoteId) || run.RemoteId!.Length > 200)
        {
            return "invalid_message";
        }
        var mailbox = await db
            .Mailboxes.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == run.AccountId && row.Provider == provider, ct);
        if (mailbox == null)
        {
            return "not_allowed";
        }
        var allows = await preferences.For(db, mailbox, ct);
        run.Configure(allows);
        if (mailbox.DisconnectedUtc != null || mailboxes.Find(mailbox.Id) == null)
        {
            return "disconnected";
        }
        if (mailbox.KeptUtc == null && !allows.Wants(MessageOperations.Sorting))
        {
            return allows.Problem(MessageOperations.Sorting) ?? "not_kept";
        }
        var receipt = await db
            .Receipts.AsNoTracking()
            .SingleOrDefaultAsync(
                row =>
                    row.MailboxId == mailbox.Id && row.Provider == provider && row.ExternalId == run.RemoteId,
                ct
            );
        run.NewReceipt = receipt == null;
        run.Receipt = receipt ?? EmailRows.Receipt(mailbox, run.RemoteId, clock.GetUtcNow());
        return null;
    }

    private async Task<string?> Sms(
        MessagesDbContext db,
        string provider,
        ReplayRun run,
        CancellationToken ct
    )
    {
        var phone = await store.Phone(db, ct);
        if (phone == null || phone.Id != run.AccountId)
        {
            return "phone_changed";
        }
        run.Configure(await preferences.For(db, phone, ct));
        run.Receipt = await db
            .Receipts.AsNoTracking()
            .SingleOrDefaultAsync(
                receipt =>
                    receipt.Channel == MessageChannels.Sms
                    && receipt.Provider == provider
                    && db.Messages.Any(row =>
                        row.Id == run.MessageId
                        && row.ReceiptId == receipt.Id
                        && row.Direction == MessageEntry.In
                        && row.Channel == MessageChannels.Sms
                    ),
                ct
            );
        return run.Receipt == null ? "missing" : null;
    }
}
