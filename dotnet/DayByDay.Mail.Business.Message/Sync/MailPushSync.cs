using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Models.Assistant.Constants;

namespace DayByDay.Mail.Business.Message.Sync;

internal sealed record MailNotice(string EmailAddress, ulong HistoryId);

// Process a verified Pub/Sub notification for the user this scope acts for, synchronously. A 503 asks Pub/Sub to
// deliver it again, which continues a window that did not finish. Messages are marked before any provider call.
// The budget leaves room for one OpenAI call inside the tunnel's response timeout.
internal sealed class MailPushSync(
    MailStore store,
    MailInstallation installation,
    GoogleMail gmail,
    IGoogleMailCredentials credentials,
    IOpenAiService openai,
    MailTriage triage,
    TimeProvider clock
)
{
    internal static readonly TimeSpan Budget = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Renewal = TimeSpan.FromDays(3);
    private const int MaxMessages = 200;

    public MailState Current() => store.Read();

    public async Task<bool> Run(MailNotice notice, CancellationToken ct)
    {
        var state = store.Read();
        if (
            state.HistoryId is not { } cursor
            || state.WatchEmail == null
            || !notice.EmailAddress.Equals(state.WatchEmail, StringComparison.OrdinalIgnoreCase)
            || notice.HistoryId <= cursor
        )
        {
            return true;
        }
        var access = await credentials.GetAccess(ct);
        if (access == null || !access.Email.Equals(state.WatchEmail, StringComparison.OrdinalIgnoreCase))
        {
            store.Update(current =>
                current with
                {
                    LastSyncUtc = clock.GetUtcNow(),
                    LastError = "gmail_disconnected",
                }
            );
            return true;
        }

        var changes = await gmail.History(
            access.Token,
            state.Progress ?? new MailProgress(cursor),
            MaxMessages,
            ct
        );
        if (changes == null)
        {
            // Gmail keeps a limited history. Resume from now and report the gap.
            var latest = await gmail.Latest(access.Token, ct);
            store.Update(current =>
                current with
                {
                    HistoryId = latest,
                    Progress = null,
                    LastSyncUtc = clock.GetUtcNow(),
                    LastError = "history_expired",
                }
            );
            return true;
        }

        var started = clock.GetUtcNow();
        var (model, problem) = await Model(state, ct);
        int checkedCount = 0,
            skipped = 0,
            ignored = 0,
            created = 0,
            failed = 0;
        string? error = null;
        var progress = changes.Next;
        // Without triage there is nothing to read. The cursor still advances.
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
                var result = await triage.Handle(
                    access,
                    id,
                    state,
                    model ?? throw new ApiErrorException(problem ?? "openai_model_required"),
                    ct
                );
                switch (result)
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
            if (
                current.HistoryId != cursor
                || !string.Equals(current.WatchEmail, notice.EmailAddress, StringComparison.OrdinalIgnoreCase)
            )
            {
                return current;
            }
            var next = current with
            {
                HistoryId = progress == null ? Math.Max(changes.Latest, cursor) : cursor,
                Progress = progress,
            };
            // Gmail also notifies for read and label changes. Keep the last review until new mail is reviewed.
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

    // Describe the selected connection for activity details, or name what keeps it from answering.
    private async Task<(string? Model, string? Problem)> Model(MailState state, CancellationToken ct)
    {
        if (!state.TriageEnabled)
        {
            return (null, null);
        }
        var status = await openai.Status(ct);
        var (model, effort, through) =
            status.Provider == OpenAiProviders.Platform
                ? (status.Platform.Model, status.Platform.Effort, "the OpenAI Platform")
                : (status.ChatGpt.Model, status.ChatGpt.Effort, "the ChatGPT plan");
        return status.Ready && model != null
            ? (effort == null ? $"{model} through {through}" : $"{model} ({effort}) through {through}", null)
            : (null, status.Problem);
    }

    private async Task Renew(MailState state, GoogleMailAccess access, CancellationToken ct)
    {
        if (installation.Read().Topic is not { } topic || state.WatchExpiresUtc - clock.GetUtcNow() > Renewal)
        {
            return;
        }
        try
        {
            var (_, expires) = await gmail.StartWatch(access.Token, topic, ct);
            store.Update(current => current with { WatchExpiresUtc = expires });
        }
        catch (ApiErrorException failure)
        {
            store.Update(current => current with { LastError = failure.Message });
        }
    }
}
