using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Email.BusinessRules;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Conversation;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

internal static class ReplayRules
{
    public static void Validate(MessageReplayRequestDto request)
    {
        if (
            request.AccountId == Guid.Empty
            || request.Channel == null
            || !MessageChannels.All.Contains(request.Channel)
        )
        {
            throw Invalid("accountId", "Name one account and its channel, email or sms.");
        }
        var selected = request.MessageIds != null || request.RemoteIds != null;
        if (
            selected && (request.Limit != null || request.PageToken != null)
            || request.MessageIds != null && request.RemoteIds != null
        )
        {
            throw Invalid(
                "messageIds",
                "Use saved IDs, mailbox IDs or a page of recent messages separately."
            );
        }
        if (
            (request.MessageIds?.Length ?? request.RemoteIds?.Length ?? request.Limit)
            is < 1
                or > MessageLimits.MaxReplay
        )
        {
            throw Invalid("limit", $"Choose 1 to {MessageLimits.MaxReplay} messages.");
        }
        if (
            request.MessageIds is { } ids
            && (ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Length)
        )
        {
            throw Invalid("messageIds", "Name each saved message once.");
        }
        if (request.RemoteIds is { } remote)
        {
            if (request.Channel != MessageChannels.Email || remote.Distinct().Count() != remote.Length)
            {
                throw Invalid("remoteIds", "Name each mailbox message once, for email only.");
            }
            foreach (var id in remote)
            {
                if (MailboxRules.RemoteId(id).Length > 200)
                {
                    throw Invalid("remoteIds", "Use mailbox IDs of up to 200 characters.");
                }
            }
        }
        MailboxRules.Page(request.PageToken);
    }

    public static ApiErrorException Invalid(string field, string rule) =>
        ApiErrorException.Rejected("invalid_message", field, rule);

    // Re-evaluation can find a new answer. The first effect or a person's decision still wins, including an
    // outstanding offer, a dismissal or a task that the person has since undone.
    public static string? Protected(MessageEntry message) =>
        message.Effect is MessageEntry.Applied or MessageEntry.Dismissed ? "reviewed"
        : message.Effect is MessageEntry.Offered or MessageEntry.Suggested ? "pending_review"
        : message.Effect != null
        || message.Kind
            is MessageEntry.Done
                or MessageEntry.Snooze
                or MessageEntry.Confirm
                or MessageEntry.Reply
            ? "already_performed"
        : message.Kind == MessageEntry.Unmatched && !message.NeedsReview ? "reviewed"
        : null;
}
