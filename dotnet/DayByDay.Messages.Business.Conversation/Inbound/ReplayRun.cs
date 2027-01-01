using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;

namespace DayByDay.Messages.Business.Conversation.Inbound;

// An explicit request, never reconstructed by the worker. Only the report lives for the duration of the call.
// The receipt, stage reservations, effects, dispatch keys and counters remain in the database.
internal sealed record Arrival(Guid Id, ReplayRun? Replay);

internal sealed class ReplayRun(TimeProvider clock, Guid accountId, Guid? localId, string? remoteId)
{
    public Guid AccountId => accountId;
    public Guid? MessageId { get; set; } = localId;
    public string? RemoteId { get; set; } = remoteId;
    public ReceiptEntry? Receipt { get; set; }
    public bool NewReceipt { get; set; }
    public bool Existing { get; set; }
    public bool? Kept { get; set; }
    public bool? Verified { get; set; }
    public bool ExistingConversation { get; set; }
    public MessageOutcomeDto[] Previous { get; set; } = [];
    public MessageReplayChoiceDto[] Choices { get; private set; } = [];

    public Step Intake { get; } = new(MessageStages.Intake, clock);
    public Step Reply { get; } = new(MessageStages.Reply, clock);
    public Step Sorting { get; } = new(MessageStages.Sorting, clock);
    public Step Review { get; } = new(MessageStages.Review, clock);

    public void Configure(PreferenceRules.Effective allows)
    {
        Choices =
        [
            .. MessageOperations.All.Select(operation =>
            {
                var choice = allows.Choices[operation];
                var (state, reason) = allows.States[operation];
                return new MessageReplayChoiceDto(operation, choice.Value, choice.Origin, state, reason);
            }),
        ];
    }

    public Letter? Skip(string reason)
    {
        Intake.End(MessageResults.Skipped, reason);
        return null;
    }

    public sealed class Step(string stage, TimeProvider clock)
    {
        private DateTimeOffset? started;
        private OpenAiModelDto? model;
        private string? prompt;
        public string? Prompt => prompt;
        public DateTimeOffset? Started => started;
        public string? Proposal { get; set; }
        public Guid? ThreadId { get; set; }
        public string? Duplicate { get; set; }
        public MessageReplayStageDto? Result { get; private set; }

        public void Start() => started ??= clock.GetUtcNow();

        public void Ask(OpenAiModelDto selected, string version)
        {
            model = selected;
            prompt = version;
        }

        public void End(
            string status,
            string? reason = null,
            PlannerItem? target = null,
            bool performed = false,
            string? kind = null,
            string? effect = null
        )
        {
            var now = clock.GetUtcNow();
            var called = prompt != null;
            var eligible = called || status is not (MessageResults.Skipped or MessageResults.Failed);
            var validation = status switch
            {
                _ when reason is "changed" or "unverified" => "blocked",
                _ when reason == "unclear" => "unclear",
                MessageResults.Failed => "failed",
                MessageResults.Skipped => "blocked",
                MessageResults.Unclear => "unclear",
                MessageResults.Waiting => "pending",
                _ => "passed",
            };
            Result = new(
                stage,
                status,
                reason,
                called ? OutcomeEntry.Ai : OutcomeEntry.Rule,
                started ?? now,
                now,
                eligible,
                validation,
                called,
                model?.Model,
                model?.Effort,
                prompt,
                Proposal,
                performed ? effect ?? status : null,
                target?.Kind ?? kind,
                target?.Id,
                target?.Version,
                ThreadId,
                Duplicate,
                performed
            );
        }

        public MessageReplayStageDto OrSkip(string reason)
        {
            if (Result == null)
            {
                End(MessageResults.Skipped, reason);
            }
            return Result!;
        }
    }

    public MessageReplayResult Report(MessageEntry? message, string? failure = null)
    {
        if (failure != null)
        {
            var failed =
                Intake.Result == null ? Intake
                : Reply.Result == null ? Reply
                : Sorting;
            failed.End(MessageResults.Failed, failure);
        }
        var intake = Intake.OrSkip("changed");
        var reply = Reply.OrSkip(intake.Reason ?? "nothing_waits");
        var sorting = Sorting.OrSkip(
            reply.Reason ?? intake.Reason ?? (reply.Performed ? "already_performed" : "nothing_waits")
        );
        if (message?.NeedsReview == true)
        {
            Review.ThreadId = message.ConversationId;
            Review.Proposal = message.Effect;
            Review.End(
                MessageResults.Waiting,
                message.Effect == null ? message.Reason ?? "unclear" : "pending_review"
            );
        }
        var review = Review.OrSkip(
            Previous.FirstOrDefault(row => row.Stage == MessageStages.Review)?.Status
                ?? sorting.Reason
                ?? "nothing_waits"
        );
        return new(
            MessageId,
            RemoteId,
            NewReceipt ? message?.ReceiptId : Receipt?.Id,
            message?.ConversationId,
            message?.State,
            message?.Effect,
            message?.Version,
            message?.NeedsReview == true,
            Existing,
            Kept,
            Verified,
            ExistingConversation,
            Choices,
            Previous,
            [intake, reply, sorting, review]
        );
    }
}
