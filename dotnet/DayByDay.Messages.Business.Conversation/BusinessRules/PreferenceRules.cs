using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;

namespace DayByDay.Messages.Business.Conversation.BusinessRules;

// What a user chose for OpenAI, and what of it counts for one account now. A choice of the account comes before the one of its
// channel, and that one before the choice for all messages. A pause, a missing agreement or something else that is missing
// always comes first, and no choice is lost by it.
internal static class PreferenceRules
{
    public const string On = "on";
    public const string Off = "off";

    // Dates in email are read in this time zone until the user chooses one.
    public const string UsualZone = "America/Vancouver";

    // Where a value comes from.
    public const string Default = "default";
    public const string Personal = "personal";
    public const string Channel = "channel";
    public const string Account = "account";

    // What a choice comes to now.
    public const string Enabled = "enabled";
    public const string Disabled = "disabled";
    public const string Paused = "paused";
    public const string Permission = "permission";
    public const string Unavailable = "unavailable";
    public const string Blocked = "blocked";

    // The rows of one account. One that the user never saved is null.
    public sealed record Scopes(
        PreferenceEntry? Personal = null,
        PreferenceEntry? Channel = null,
        PreferenceEntry? Account = null
    )
    {
        // The narrowest one first, with its name.
        public IEnumerable<(string Origin, PreferenceEntry Row)> Rows =>
            new[]
            {
                (PreferenceRules.Account, Account),
                (PreferenceRules.Channel, Channel),
                (PreferenceRules.Personal, Personal),
            }
                .Where(scope => scope.Item2 != null)
                .Select(scope => (scope.Item1, scope.Item2!));
    }

    // What has to be true besides the choices. Service is why OpenAI cannot be asked, or null. Commands and Actions count for
    // text messages: what the user agreed to for their own phone, and what an admin turned on. Kept says that the content of
    // the messages is saved here, and Connected that the account works.
    public sealed record Facts(
        string Channel,
        string? Service = null,
        bool Commands = true,
        bool Actions = true,
        bool Kept = true,
        bool Connected = true
    );

    public sealed record Choice(string Value, string Origin);

    // What counts for the messages of one account now, with everything above already looked at.
    public sealed record Effective(
        IReadOnlyDictionary<string, Choice> Choices,
        IReadOnlyDictionary<string, (string State, string? Reason)> States,
        string Creation,
        bool Notices,
        string? TaskListId,
        string Zone
    )
    {
        // Local times of the user are read in this zone.
        public TimeZoneInfo Local => LocalTime.Find(Zone) ?? TimeZoneInfo.Utc;

        // Nobody chose anything, because the account is gone.
        public static readonly Effective None = Resolve(new(), new(""));

        public bool Is(string operation) => States[operation].State == Enabled;

        // The user chose it and nothing of theirs holds it back, whether or not it works at this moment. A message that arrives
        // meanwhile still says that nobody looked at it.
        public bool Wants(string operation) => States[operation].State is Enabled or Unavailable or Blocked;

        // Why something that the user chose does not happen now. Null when it happens, and when they did not choose it.
        public string? Problem(string operation) =>
            States[operation] is { State: not (Enabled or Disabled) } state ? state.Reason : null;
    }

    public static string? Own(PreferenceEntry? row, string operation) =>
        operation == MessageOperations.Creation
            ? row?.Creation
            : operation switch
            {
                MessageOperations.Replies => row?.Replies,
                MessageOperations.Matching => row?.Matching,
                MessageOperations.Confirmations => row?.Confirmations,
                MessageOperations.Actions => row?.Actions,
                MessageOperations.Relay => row?.Relay,
                MessageOperations.Sorting => row?.Sorting,
                MessageOperations.Linking => row?.Linking,
                MessageOperations.Suggestions => row?.Suggestions,
                _ => throw new ArgumentOutOfRangeException(nameof(operation)),
            } switch
            {
                true => On,
                false => Off,
                null => null,
            };

    // Everything is off until the user turns it on.
    public static Choice Choose(Scopes scopes, string operation)
    {
        foreach (var (origin, row) in scopes.Rows)
        {
            if (Own(row, operation) is { } value)
            {
                return new(value, origin);
            }
        }
        return new(Off, Default);
    }

    // What the choice comes to, with the reason when it does not do what was chosen. The first thing in the way is named.
    public static (string State, string? Reason) State(Scopes scopes, string operation, Facts facts)
    {
        if (Choose(scopes, operation).Value == Off)
        {
            return (Disabled, null);
        }
        if (scopes.Rows.Any(scope => scope.Row.PausedUtc != null))
        {
            return (Paused, "paused");
        }
        if (scopes.Account?.AllowedUtc == null)
        {
            return (Permission, "not_allowed");
        }
        // An agreement from before covers what the account itself says, and nothing that a wider scope would add.
        if (scopes.Account.AllowedNotice == MessageNotices.Former && Own(scopes.Account, operation) == null)
        {
            return (Permission, "new_notice");
        }
        if (!facts.Connected)
        {
            return (Unavailable, "disconnected");
        }
        if (facts.Service != null)
        {
            return (Unavailable, facts.Service);
        }
        return Missing(scopes, operation, facts) is { } reason ? (Blocked, reason) : (Enabled, null);
    }

    // The same for all messages or a whole channel, where each account still needs an agreement of its own.
    public static (string State, string? Reason) Wide(Scopes scopes, string operation, Facts facts) =>
        Choose(scopes, operation).Value == Off ? (Disabled, null)
        : scopes.Rows.Any(scope => scope.Row.PausedUtc != null) ? (Paused, "paused")
        : facts.Service != null ? (Unavailable, facts.Service)
        : Missing(scopes, operation, facts) is { } reason ? (Blocked, reason)
        : (Enabled, null);

    public static Effective Resolve(Scopes scopes, Facts facts)
    {
        var states = MessageOperations.All.ToDictionary(
            operation => operation,
            operation => State(scopes, operation, facts),
            StringComparer.Ordinal
        );
        return new(
            MessageOperations.All.ToDictionary(
                operation => operation,
                operation => Choose(scopes, operation)
            ),
            states,
            states[MessageOperations.Creation].State == Enabled
                ? Choose(scopes, MessageOperations.Creation).Value
                : PreferenceEntry.Off,
            Notices(scopes).Value,
            List(scopes).Value,
            Zone(scopes).Value
        );
    }

    // The bell says what was added without the user, until they turn it off.
    public static (bool Value, string Origin) Notices(Scopes scopes) =>
        scopes
            .Rows.Where(scope => scope.Row.Notices != null)
            .Select(scope => (scope.Row.Notices!.Value, scope.Origin))
            .FirstOrDefault((true, Default));

    public static (string? Value, string Origin) List(Scopes scopes) =>
        scopes
            .Rows.Where(scope => scope.Row.TaskListId != null)
            .Select(scope => (scope.Row.TaskListId, scope.Origin))
            .FirstOrDefault((null, Default));

    // Text messages do not ask for it, because a phone has a time zone of its own.
    public static (string Value, string Origin) Zone(Scopes scopes) =>
        scopes
            .Rows.Where(scope => scope.Row.Zone != null)
            .Select(scope => (scope.Row.Zone!, scope.Origin))
            .FirstOrDefault((UsualZone, Default));

    // What one operation needs besides its own choice.
    private static string? Missing(Scopes scopes, string operation, Facts facts)
    {
        bool Chosen(string other) => Choose(scopes, other).Value != Off;
        var sms = facts.Channel == MessageChannels.Sms;
        return operation switch
        {
            MessageOperations.Replies => facts.Kept ? null : "not_kept",
            MessageOperations.Matching or MessageOperations.Confirmations => !Chosen(
                MessageOperations.Replies
            )
                ? "needs_replies"
            : facts.Kept ? null
            : "not_kept",
            MessageOperations.Actions or MessageOperations.Relay => !Chosen(MessageOperations.Replies)
                ? "needs_replies"
            : !facts.Kept ? "not_kept"
            : !facts.Commands ? "commands_off"
            : operation == MessageOperations.Actions && !facts.Actions ? "actions_off"
            : null,
            // A note to the service number could be the answer to a person who waits, so the replies are read first.
            MessageOperations.Sorting => sms && !Chosen(MessageOperations.Replies) ? "needs_replies" : null,
            _ => !Chosen(MessageOperations.Sorting) ? "needs_sorting"
            : sms && !Chosen(MessageOperations.Replies) ? "needs_replies"
            // A review shows the words that the offer came from, and a link belongs to a conversation.
            : !facts.Kept
            && (
                operation != MessageOperations.Creation
                || Choose(scopes, MessageOperations.Creation).Value == PreferenceEntry.Review
            )
                ? "not_kept"
            : null,
        };
    }
}
