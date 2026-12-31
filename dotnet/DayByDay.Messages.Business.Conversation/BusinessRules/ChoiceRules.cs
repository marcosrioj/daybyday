using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Models.Messages.Dtos.Settings;
using DayByDay.Planning.Business.TaskItem.BusinessRules;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// The choices of one scope as they are saved, whether they come from the settings page or from a backup.
internal static class ChoiceRules
{
    // A list is also found by the ID that it has at a connected provider.
    private const int MaxListId = 512;

    public static MessageChoiceDto Of(MessageAiRequestDto request) =>
        new(
            request.Channel,
            null,
            null,
            request.Paused,
            request.Replies,
            request.Matching,
            request.Confirmations,
            request.Actions,
            request.Relay,
            request.Sorting,
            request.Creation,
            request.Linking,
            request.Suggestions,
            request.Notices,
            request.TaskListId,
            request.Zone
        );

    public static MessageChoiceDto Of(PreferenceEntry row, string? provider, string? address) =>
        new(
            row.Channel,
            provider,
            address,
            row.PausedUtc != null,
            row.Replies,
            row.Matching,
            row.Confirmations,
            row.Actions,
            row.Relay,
            row.Sorting,
            row.Creation,
            row.Linking,
            row.Suggestions,
            row.Notices,
            row.TaskListId,
            row.Zone,
            row.UnlinkedKeepDays
        );

    // Nothing chosen: every question goes to the wider scope.
    public static MessageChoiceDto Nothing(string channel, string? provider, string? address) =>
        new(
            channel,
            provider,
            address,
            false,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null
        );

    public static void Check(MessageChoiceDto choice)
    {
        if (
            choice.UnlinkedKeepDays != null
            && (choice.Channel != "" || choice.UnlinkedKeepDays is < 1 or > 1095)
        )
        {
            throw Rejected("unlinkedKeepDays", "Choose 1 to 1095 days for all messages.");
        }
        if (choice.Channel != "" && !MessageChannels.All.Contains(choice.Channel))
        {
            throw Rejected("channel", "Use sms, email or an empty text for all messages.");
        }
        if (
            choice.Creation
            is not (null or PreferenceEntry.Off or PreferenceEntry.Review or PreferenceEntry.Automatic)
        )
        {
            throw Rejected("creation", "Use off, review or automatic.");
        }
        if (choice.Zone is { Length: > 0 } zone && LocalTime.Find(zone) == null)
        {
            throw Rejected("zone", "Use an IANA time zone such as America/Toronto.");
        }
        if (choice is { Channel: MessageChannels.Sms, Zone.Length: > 0 })
        {
            throw Rejected("zone", "Texts use the time zone of the phone. Change it in the SMS settings.");
        }
        if (choice.TaskListId?.Length > MaxListId)
        {
            throw Rejected("taskListId", "Choose one of your task lists.");
        }
    }

    // Whether something is turned on, or begins to follow a wider scope. What the user agreed to before does not cover that.
    public static bool Widens(PreferenceEntry row, MessageChoiceDto next) =>
        Wider(row.Replies, next.Replies)
        || Wider(row.Matching, next.Matching)
        || Wider(row.Confirmations, next.Confirmations)
        || Wider(row.Actions, next.Actions)
        || Wider(row.Relay, next.Relay)
        || Wider(row.Sorting, next.Sorting)
        || Wider(row.Linking, next.Linking)
        || Wider(row.Suggestions, next.Suggestions)
        || (
            next.Creation != row.Creation
            && next.Creation != PreferenceEntry.Off
            && row.Creation != PreferenceEntry.Automatic
        );

    public static void Set(PreferenceEntry row, MessageChoiceDto choice, DateTimeOffset now)
    {
        row.Replies = choice.Replies;
        row.Matching = choice.Matching;
        row.Confirmations = choice.Confirmations;
        row.Actions = choice.Actions;
        row.Relay = choice.Relay;
        row.Sorting = choice.Sorting;
        row.Creation = choice.Creation;
        row.Linking = choice.Linking;
        row.Suggestions = choice.Suggestions;
        row.Notices = choice.Notices;
        row.TaskListId = Text(choice.TaskListId);
        row.Zone = Text(choice.Zone);
        row.PausedUtc = choice.Paused ? row.PausedUtc ?? now : null;
        row.Version++;
        row.UpdatedUtc = now;
    }

    public static ApiErrorException Rejected(string field, string reason) =>
        ApiErrorException.Rejected("invalid_message", field, reason);

    private static bool Wider(bool? was, bool? now) => now != was && now != false;

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
