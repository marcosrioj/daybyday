using DayByDay.Models.Messages.Constants;

namespace DayByDay.Messages.Business.Conversation.Sms.BusinessRules;

// The last decision before a message goes to the provider. Everything is read again at that moment, because a message can
// wait for hours and the person, the record or the settings can change in between.
internal static class DispatchRules
{
    public sealed record Facts(
        DateTimeOffset NowUtc,
        DateTimeOffset ExpiresUtc,
        bool Active,
        bool SameProvider,
        bool Stopped,
        bool Held,
        bool CaughtUp,
        bool FeatureOn,
        bool UseCovered,
        bool CountryCovered,
        bool AssignmentOpen,
        bool AssignmentSuspended,
        bool LineReady,
        bool SamePhone,
        bool Paused,
        bool Consented,
        bool Suppressed,
        bool SameItem,
        bool ThreadOpen,
        DateTimeOffset? QuietUntilUtc,
        bool WithinBudget,
        bool WithinDailyLimits,
        DateTimeOffset NextDayUtc
    );

    // Send, or the state that ends the message, or the time to look again.
    public sealed record Verdict(bool Send, string? State, string? Reason, DateTimeOffset? AgainUtc)
    {
        public static readonly Verdict Go = new(true, null, null, null);
    }

    public static Verdict Decide(Facts facts)
    {
        // These end the message. The person's own choice comes first.
        if (facts.Suppressed)
        {
            return End(MessageStates.Suppressed, "opted_out");
        }
        if (!facts.Consented)
        {
            return End(MessageStates.Suppressed, "no_consent");
        }
        if (!facts.Active)
        {
            return End(MessageStates.Cancelled, "account_disabled");
        }
        if (!facts.SamePhone)
        {
            return End(MessageStates.Cancelled, "phone_changed");
        }
        if (!facts.AssignmentOpen)
        {
            return End(MessageStates.Cancelled, "number_changed");
        }
        // A message made in simulation never goes to a provider, and the other way round.
        if (!facts.SameProvider)
        {
            return End(MessageStates.Cancelled, "mode_changed");
        }
        if (!facts.SameItem)
        {
            return End(MessageStates.Cancelled, "item_changed");
        }
        if (!facts.ThreadOpen)
        {
            return End(MessageStates.Cancelled, "closed");
        }
        if (facts.NowUtc >= facts.ExpiresUtc)
        {
            return End(MessageStates.Expired, "too_late");
        }

        // These pass. The message waits and is decided again, until it expires.
        if (facts.Held)
        {
            return Wait(facts, "held", TimeSpan.FromMinutes(5));
        }
        if (facts.Stopped)
        {
            return Wait(facts, "stopped", TimeSpan.FromMinutes(1));
        }
        if (!facts.CaughtUp)
        {
            return Wait(facts, "catching_up", TimeSpan.FromMinutes(1));
        }
        if (!facts.FeatureOn || !facts.UseCovered || !facts.CountryCovered)
        {
            return Wait(facts, "not_enabled", TimeSpan.FromMinutes(5));
        }
        if (facts.AssignmentSuspended || !facts.LineReady)
        {
            return Wait(facts, "number_not_ready", TimeSpan.FromMinutes(5));
        }
        if (facts.Paused)
        {
            return Wait(facts, "paused", TimeSpan.FromMinutes(1));
        }
        if (facts.QuietUntilUtc is { } quiet)
        {
            return Until(facts, "quiet_hours", quiet);
        }
        if (!facts.WithinDailyLimits)
        {
            return Until(facts, "daily_limit", facts.NextDayUtc);
        }
        return facts.WithinBudget ? Verdict.Go : Wait(facts, "budget", TimeSpan.FromHours(1));
    }

    private static Verdict End(string state, string reason) => new(false, state, reason, null);

    private static Verdict Wait(Facts facts, string reason, TimeSpan time) =>
        Until(facts, reason, facts.NowUtc + time);

    // A message that cannot go before it expires ends now, so that nobody waits for it.
    private static Verdict Until(Facts facts, string reason, DateTimeOffset again) =>
        again >= facts.ExpiresUtc && reason is "quiet_hours" or "daily_limit"
            ? End(MessageStates.Expired, reason)
            : new(false, null, reason, again < facts.ExpiresUtc ? again : facts.ExpiresUtc);
}
