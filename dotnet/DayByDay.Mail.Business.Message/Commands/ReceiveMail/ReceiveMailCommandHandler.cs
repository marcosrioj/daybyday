using System.Text;
using System.Text.Json;
using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Mail.Business.Message.Google;
using DayByDay.Mail.Business.Message.Sync;
using DayByDay.Models.Assistant.Constants;
using MediatR;
using Microsoft.IdentityModel.Tokens;

namespace DayByDay.Mail.Business.Message.Commands.ReceiveMail;

// Process a verified Pub/Sub notification synchronously. A 503 asks Pub/Sub to deliver it again,
// which continues a window that did not finish. Messages are marked before any provider call.
// The budget leaves room for one OpenAI call inside the tunnel's response timeout.
internal sealed class ReceiveMailCommandHandler(
    PushToken token,
    MailStore store,
    MailGate gate,
    MailEndpoint endpoint,
    GoogleMail gmail,
    IGoogleMailCredentials credentials,
    IOpenAiService openai,
    MailTriage triage,
    TimeProvider clock
) : IRequestHandler<ReceiveMailCommand, bool>
{
    internal static readonly TimeSpan Budget = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Renewal = TimeSpan.FromDays(3);
    private const int MaxMessages = 200;

    private sealed record Notification(string EmailAddress, ulong HistoryId);

    public async Task<bool> Handle(ReceiveMailCommand command, CancellationToken ct)
    {
        var settings = store.Read();
        if (
            endpoint.Push is not { } audience
            || settings.ServiceAccount == null
            || settings.Subscription == null
        )
        {
            throw ApiErrorException.Denied;
        }
        await token.Verify(command.Authorization, audience, settings.ServiceAccount, ct);
        if (command.Request.Subscription != settings.Subscription)
        {
            throw new ApiErrorException("invalid_origin", 403);
        }
        // Acknowledge malformed or foreign notifications so Pub/Sub does not repeat them.
        if (Read(command.Request.Message.Data) is not { } notice)
        {
            return true;
        }
        if (!await gate.Sync.WaitAsync(TimeSpan.FromSeconds(2), ct))
        {
            throw new ApiErrorException("mail_sync_busy", 503);
        }
        try
        {
            return await Sync(notice, ct);
        }
        finally
        {
            gate.Sync.Release();
        }
    }

    private async Task<bool> Sync(Notification notice, CancellationToken ct)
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
        if (state.Topic == null || state.WatchExpiresUtc - clock.GetUtcNow() > Renewal)
        {
            return;
        }
        try
        {
            var (_, expires) = await gmail.StartWatch(access.Token, state.Topic, ct);
            store.Update(current => current with { WatchExpiresUtc = expires });
        }
        catch (ApiErrorException failure)
        {
            store.Update(current => current with { LastError = failure.Message });
        }
    }

    private static Notification? Read(string data)
    {
        try
        {
            if (data.Length > 4096)
            {
                return null;
            }
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(data);
            }
            catch (FormatException)
            {
                bytes = Base64UrlEncoder.DecodeBytes(data);
            }
            using var document = JsonDocument.Parse(Encoding.UTF8.GetString(bytes));
            var root = document.RootElement;
            var email = root.GetProperty("emailAddress").GetString();
            var history = root.GetProperty("historyId");
            var value =
                history.ValueKind == JsonValueKind.Number
                    ? history.GetUInt64()
                    : ulong.Parse(
                        history.GetString() ?? "",
                        System.Globalization.CultureInfo.InvariantCulture
                    );
            return email is { Length: > 3 and <= 320 } ? new Notification(email, value) : null;
        }
        catch (Exception error)
            when (error
                    is FormatException
                        or JsonException
                        or KeyNotFoundException
                        or InvalidOperationException
                        or OverflowException
                        or ArgumentException
            )
        {
            return null;
        }
    }
}
