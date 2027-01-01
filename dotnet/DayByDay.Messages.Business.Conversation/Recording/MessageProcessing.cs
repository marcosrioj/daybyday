using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Messages.Business.Conversation.Inbound;
using DayByDay.Messages.Common.Persistence.DbContext;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using DayByDay.Models.Messages.Constants;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Messages.Business.Conversation.Recording;

// A private snapshot for the planner's activity entry. An offer keeps it encrypted with the proposal until
// the user decides. Only the decisions travel with it, never addresses, message text or model output.
internal sealed record MessageProcessing(string Arrival, string Reply, string Sorting)
{
    public sealed record Sort(
        string Status,
        string Decision,
        string Choice,
        OpenAiModelDto Model,
        string Prompt,
        DateTimeOffset StartedUtc
    );

    public FieldChange[] Fields(DateTimeOffset now, bool reviewed = false) =>
        [
            new("Message · Arrival", null, Arrival),
            new("Message · Reply", null, Reply),
            new("Message · Sorting", null, Sorting),
            new(
                "Message · Review",
                null,
                reviewed
                    ? $"User · applied\n{Time(now)}"
                    : $"Rule · skipped · No approval required\n{Time(now)}"
            ),
        ];

    private static string Time(DateTimeOffset time) =>
        FormattableString.Invariant($"{time.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff} UTC");

    public static async Task<MessageProcessing> Capture(
        MessagesDbContext db,
        MessageEntry message,
        ReplayRun? replay,
        OpenAiModelDto? replyModel,
        DateTimeOffset now,
        CancellationToken ct,
        Sort? sort = null,
        bool completion = false
    )
    {
        // A replay never borrows a decision from the original arrival.
        var saved =
            replay == null
                ? await db
                    .Outcomes.AsNoTracking()
                    .Where(row => row.MessageId == message.Id)
                    .ToDictionaryAsync(row => row.Stage, ct)
                : null;

        string Stage(string stage, ReplayRun.Step? run, OpenAiModelDto? model = null, string? status = null)
        {
            var fresh = run?.Result;
            var prior = saved?.GetValueOrDefault(stage);
            var result = status ?? fresh?.Status ?? prior?.Status;
            if (result == null)
            {
                return "No recorded decision";
            }
            var reason = fresh?.Reason ?? prior?.Reason;
            var prompt = fresh?.PromptVersion ?? run?.Prompt ?? prior?.Prompt;
            var actor = fresh?.Actor ?? prior?.Actor;
            var by = prompt != null || model != null || actor == OutcomeEntry.Ai ? "OpenAI" : "Rule";
            var start = fresh?.StartedUtc ?? run?.Started ?? prior?.StartedUtc ?? now;
            var finish = fresh?.FinishedUtc ?? prior?.FinishedUtc ?? now;
            var details = Describe(by, result, reason, start, finish, model, prompt);
            if (fresh != null)
            {
                details += $"\nValidation · {fresh.Validation}";
                if (fresh.ProposedEffect != null)
                {
                    details += $"\nProposed · {fresh.ProposedEffect}";
                }
                if (fresh.DuplicateMatch != null)
                {
                    details += $"\nDuplicate · {fresh.DuplicateMatch}";
                }
            }
            return details;
        }

        var origin = replay != null ? "Reprocessed" : "Received";
        var channel = message.Channel == MessageChannels.Sms ? "SMS" : "Email";
        var arrival = $"{origin} · {channel} · {Stage(MessageStages.Intake, replay?.Intake)}";
        arrival += $"\nSaved ID · {message.Id}";
        var reply = Stage(
            MessageStages.Reply,
            replay?.Reply,
            replyModel,
            completion ? MessageResults.Completed : null
        );
        var sorting =
            completion ? $"Rule · skipped · The reply completed the task\n{Time(now)}"
            : sort == null ? Stage(MessageStages.Sorting, replay?.Sorting)
            : Describe(
                "OpenAI",
                $"{sort.Status} · {sort.Decision}\nSetting · {sort.Choice}",
                null,
                replay?.Sorting.Started ?? sort.StartedUtc,
                now,
                sort.Model,
                sort.Prompt
            );
        return new(arrival, reply, sorting);
    }

    private static string Describe(
        string by,
        string result,
        string? reason,
        DateTimeOffset start,
        DateTimeOffset finish,
        OpenAiModelDto? model,
        string? prompt
    )
    {
        var lines = new List<string> { $"{by} · {result}" };
        if (reason != null)
        {
            lines.Add($"Reason · {reason}");
        }
        if (model?.Model != null)
        {
            lines.Add($"Model · {model.Model} · Reasoning · {model.Effort ?? "default"}");
        }
        if (prompt != null)
        {
            lines.Add($"Prompt · {prompt}");
        }
        lines.Add(start == finish ? Time(start) : $"{Time(start)} – {Time(finish)}");
        return string.Join('\n', lines);
    }
}
