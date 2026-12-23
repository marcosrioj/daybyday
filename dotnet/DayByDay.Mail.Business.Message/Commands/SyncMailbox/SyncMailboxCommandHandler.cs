using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Commands.SortMail;
using DayByDay.Mail.Business.Message.Compose;
using DayByDay.Mail.Business.Message.Mailbox;
using DayByDay.Mail.Business.Message.Sync;
using MediatR;

namespace DayByDay.Mail.Business.Message.Commands.SyncMailbox;

// Runs while the provider waits for the answer. A 503 asks the provider to deliver the notification again, which continues
// a window that did not finish. Messages are marked before any provider call.
// The budget leaves room for one OpenAI call inside the tunnel's response timeout.
internal sealed class SyncMailboxCommandHandler(
    MailStore store,
    Mailboxes mailboxes,
    IOpenAiService openai,
    ISender sender,
    TimeProvider clock
) : IRequestHandler<SyncMailboxCommand, bool>
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Renewal = TimeSpan.FromDays(3);
    private const int MaxMessages = 200;

    public async Task<bool> Handle(SyncMailboxCommand command, CancellationToken ct)
    {
        var notice = command.Notice;
        var state = store.Read();
        if (state.Position is not { } position || !state.Watches(notice.Provider, notice.Email))
        {
            return true;
        }
        var access = await mailboxes.Find(ct);
        if (access == null || !state.Watches(access.Provider.Id, access.Email))
        {
            store.Update(current =>
                current with
                {
                    LastSyncUtc = clock.GetUtcNow(),
                    LastError = "mail_disconnected",
                }
            );
            return true;
        }
        var mail = access.Provider;
        if (mail.Covers(position, notice.Position))
        {
            return true;
        }

        var changes = await mail.Changes(access.Token, state.Resume ?? position, MaxMessages, ct);
        if (changes == null)
        {
            // A provider keeps a limited history. Resume from now and report the gap.
            var latest = await mail.Latest(access.Token, ct);
            store.Update(current =>
                current with
                {
                    Position = latest,
                    Resume = null,
                    LastSyncUtc = clock.GetUtcNow(),
                    LastError = "history_expired",
                }
            );
            return true;
        }

        var started = clock.GetUtcNow();
        var problem = await Problem(state, ct);
        int checkedCount = 0,
            skipped = 0,
            ignored = 0,
            created = 0,
            failed = 0;
        string? error = null;
        var progress = changes.Next;
        // Without triage there is nothing to read. The position still advances.
        foreach (var (id, before) in state.TriageEnabled ? changes.Messages : [])
        {
            if (state.Handled.Contains(id))
            {
                continue;
            }
            if (clock.GetUtcNow() - started > Budget)
            {
                progress = before;
                break;
            }
            // Record the message first. An interrupted creation is never repeated automatically.
            state = store.Update(current => current.Remember(id));
            checkedCount++;
            try
            {
                if (problem != null)
                {
                    throw new ApiErrorException(problem);
                }
                switch (await sender.Send(new SortMailCommand(access, id, state), ct))
                {
                    case TriageResult.Created:
                        created++;
                        break;
                    case TriageResult.Ignored:
                        ignored++;
                        break;
                    case TriageResult.Skipped:
                        skipped++;
                        break;
                }
            }
            catch (Exception failure) when (!ct.IsCancellationRequested)
            {
                // The message is already recorded, so every failure is counted instead of being lost.
                failed++;
                error = failure is ApiErrorException known ? known.Message : "mail_triage_failed";
                var code = error;
                state = store.Update(current => current.Fail(id, clock.GetUtcNow(), code));
            }
        }

        await Renew(state, access, ct);
        store.Update(current =>
        {
            // A concurrent stop or account change invalidates this window.
            if (current.Position != position || !current.Watches(notice.Provider, notice.Email))
            {
                return current;
            }
            var next = current with
            {
                Position = progress == null ? changes.Latest : position,
                Resume = progress,
            };
            // A provider also notifies for read and label changes. Keep the last review until new mail is reviewed.
            return checkedCount == 0
                ? next
                : next with
                {
                    LastSyncUtc = clock.GetUtcNow(),
                    LastChecked = checkedCount,
                    LastSkipped = skipped,
                    LastIgnored = ignored,
                    LastCreated = created,
                    LastFailed = failed,
                    LastError = error,
                };
        });
        return progress == null ? true : throw new ApiErrorException("mail_sync_pending", 503);
    }

    // What keeps OpenAI from answering, or null when it is ready or not needed.
    private async Task<string?> Problem(MailState state, CancellationToken ct)
    {
        if (!state.TriageEnabled)
        {
            return null;
        }
        var status = await openai.Status(ct);
        return status.Ready && status.Model != null ? null : status.Problem ?? "openai_model_required";
    }

    private async Task Renew(MailState state, MailSession access, CancellationToken ct)
    {
        if (!access.Provider.CanWatch || state.WatchExpiresUtc - clock.GetUtcNow() > Renewal)
        {
            return;
        }
        try
        {
            var watch = await access.Provider.StartWatch(access.Token, ct);
            store.Update(current => current with { WatchExpiresUtc = watch.ExpiresUtc });
        }
        catch (ApiErrorException failure)
        {
            store.Update(current => current with { LastError = failure.Message });
        }
    }
}
