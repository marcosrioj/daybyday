using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;

// What a status, a consent, a price and the last look before a send mean.
public sealed class SmsDeliveryRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

    // Everything allows this message.
    private static readonly DispatchRules.Facts Allowed = new(
        NowUtc: Now,
        ExpiresUtc: Now.AddHours(6),
        Active: true,
        SameProvider: true,
        Stopped: false,
        Held: false,
        CaughtUp: true,
        FeatureOn: true,
        UseCovered: true,
        CountryCovered: true,
        AssignmentOpen: true,
        AssignmentSuspended: false,
        LineReady: true,
        SamePhone: true,
        Paused: false,
        Consented: true,
        Suppressed: false,
        SameItem: true,
        ThreadOpen: true,
        QuietUntilUtc: null,
        WithinBudget: true,
        WithinDailyLimits: true,
        NextDayUtc: Now.AddHours(9)
    );

    [Fact]
    public void AMessageThatEverythingAllowsIsSent() =>
        Assert.Equal(DispatchRules.Verdict.Go, DispatchRules.Decide(Allowed));

    public static TheoryData<string, string, string> Endings =>
        new()
        {
            { "Suppressed", MessageStates.Suppressed, "opted_out" },
            { "Consented", MessageStates.Suppressed, "no_consent" },
            { "Active", MessageStates.Cancelled, "account_disabled" },
            { "SamePhone", MessageStates.Cancelled, "phone_changed" },
            { "AssignmentOpen", MessageStates.Cancelled, "number_changed" },
            { "SameProvider", MessageStates.Cancelled, "mode_changed" },
            { "SameItem", MessageStates.Cancelled, "item_changed" },
            { "ThreadOpen", MessageStates.Cancelled, "closed" },
        };

    [Theory]
    [MemberData(nameof(Endings))]
    public void SomeFactsEndAMessage(string fact, string state, string reason)
    {
        var facts = fact switch
        {
            "Suppressed" => Allowed with { Suppressed = true },
            "Consented" => Allowed with { Consented = false },
            "Active" => Allowed with { Active = false },
            "SamePhone" => Allowed with { SamePhone = false },
            "AssignmentOpen" => Allowed with { AssignmentOpen = false },
            "SameProvider" => Allowed with { SameProvider = false },
            "SameItem" => Allowed with { SameItem = false },
            _ => Allowed with { ThreadOpen = false },
        };
        Assert.Equal(new DispatchRules.Verdict(false, state, reason, null), DispatchRules.Decide(facts));
    }

    public static TheoryData<string, string, int> Waits =>
        new()
        {
            { "Held", "held", 5 },
            { "Stopped", "stopped", 1 },
            { "CaughtUp", "catching_up", 1 },
            { "FeatureOn", "not_enabled", 5 },
            { "UseCovered", "not_enabled", 5 },
            { "CountryCovered", "not_enabled", 5 },
            { "AssignmentSuspended", "number_not_ready", 5 },
            { "LineReady", "number_not_ready", 5 },
            { "Paused", "paused", 1 },
            { "WithinBudget", "budget", 60 },
        };

    [Theory]
    [MemberData(nameof(Waits))]
    public void OtherFactsKeepItWaiting(string fact, string reason, int minutes)
    {
        var facts = fact switch
        {
            "Held" => Allowed with { Held = true },
            "Stopped" => Allowed with { Stopped = true },
            "CaughtUp" => Allowed with { CaughtUp = false },
            "FeatureOn" => Allowed with { FeatureOn = false },
            "UseCovered" => Allowed with { UseCovered = false },
            "CountryCovered" => Allowed with { CountryCovered = false },
            "AssignmentSuspended" => Allowed with { AssignmentSuspended = true },
            "LineReady" => Allowed with { LineReady = false },
            "Paused" => Allowed with { Paused = true },
            _ => Allowed with { WithinBudget = false },
        };
        Assert.Equal(
            new DispatchRules.Verdict(false, null, reason, Now.AddMinutes(minutes)),
            DispatchRules.Decide(facts)
        );
        // It never waits past the time in which it helps.
        var soon = facts with { ExpiresUtc = Now.AddSeconds(20) };
        Assert.Equal(
            new DispatchRules.Verdict(false, null, reason, Now.AddSeconds(20)),
            DispatchRules.Decide(soon)
        );
        Assert.Equal(
            new DispatchRules.Verdict(false, MessageStates.Expired, "too_late", null),
            DispatchRules.Decide(facts with { ExpiresUtc = Now })
        );
    }

    [Fact]
    public void QuietHoursAndDailyLimitsWaitOnlyWhenTheyEndInTime()
    {
        var quiet = Allowed with { QuietUntilUtc = Now.AddHours(2) };
        Assert.Equal(
            new DispatchRules.Verdict(false, null, "quiet_hours", Now.AddHours(2)),
            DispatchRules.Decide(quiet)
        );
        Assert.Equal(
            new DispatchRules.Verdict(false, MessageStates.Expired, "quiet_hours", null),
            DispatchRules.Decide(quiet with { QuietUntilUtc = Now.AddHours(6) })
        );
        // The next day begins after the message expires.
        Assert.Equal(
            new DispatchRules.Verdict(false, MessageStates.Expired, "daily_limit", null),
            DispatchRules.Decide(Allowed with { WithinDailyLimits = false })
        );
        Assert.Equal(
            new DispatchRules.Verdict(false, null, "daily_limit", Now.AddHours(9)),
            DispatchRules.Decide(Allowed with { WithinDailyLimits = false, ExpiresUtc = Now.AddHours(20) })
        );
    }

    [Fact]
    public void ThePersonsOwnChoiceComesBeforeEveryOtherReason() =>
        Assert.Equal(
            "opted_out",
            DispatchRules
                .Decide(Allowed with { Suppressed = true, Stopped = true, Held = true, Active = false })
                .Reason
        );

    // ---- statuses ----

    [Fact]
    public void AStatusNeverGoesBack()
    {
        Assert.Equal(("sent", false), StatusRules.Merge("queued", "sent", false));
        Assert.Equal(("delivered", false), StatusRules.Merge("delivered", "sent", false));
        Assert.Equal(("sent", false), StatusRules.Merge("sent", "queued", false));
        Assert.Equal(("delivered", false), StatusRules.Merge("delivered", "delivered", false));
        Assert.Equal(("accepted", false), StatusRules.Merge(AttemptEntry.Created, "accepted", false));
        Assert.Equal(("delivered", false), StatusRules.Merge(AttemptEntry.Unknown, "delivered", false));
        // A word that the provider adds one day changes nothing.
        Assert.Equal(("sent", false), StatusRules.Merge("sent", "teleported", false));
    }

    [Fact]
    public void TwoDifferentEndsAreAConflictUntilTheProviderIsAsked()
    {
        Assert.Equal(("delivered", true), StatusRules.Merge("delivered", "undelivered", false));
        Assert.Equal(("undelivered", false), StatusRules.Merge("delivered", "undelivered", true));
        // What the provider says now does not take an end back either.
        Assert.Equal(("delivered", false), StatusRules.Merge("delivered", "sent", true));
    }

    [Theory]
    [InlineData("queued", MessageStates.Accepted)]
    [InlineData("accepted", MessageStates.Accepted)]
    [InlineData("sending", MessageStates.Accepted)]
    [InlineData("sent", MessageStates.Sent)]
    [InlineData("delivered", MessageStates.Delivered)]
    [InlineData("undelivered", MessageStates.Failed)]
    [InlineData("failed", MessageStates.Failed)]
    [InlineData("canceled", MessageStates.Cancelled)]
    [InlineData(AttemptEntry.Unknown, MessageStates.Unknown)]
    [InlineData(AttemptEntry.Created, MessageStates.Unknown)]
    public void AcceptedIsNotSentAndSentIsNotDelivered(string status, string state) =>
        Assert.Equal(state, StatusRules.Message(status));

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, null)]
    [InlineData(21610, "opted_out")]
    [InlineData(21211, "invalid_number")]
    [InlineData(21614, "not_a_mobile")]
    [InlineData(30007, "filtered")]
    [InlineData(30034, "unregistered")]
    [InlineData(20003, "credentials")]
    [InlineData(99999, "provider_error")]
    public void AnErrorCodeBecomesAReason(int? code, string? reason) =>
        Assert.Equal(reason, StatusRules.Reason(code));

    // ---- consent ----

    private static ConsentEntry Consent(
        bool granted,
        int obtained,
        int recorded,
        string method = ConsentEntry.Email
    ) =>
        new()
        {
            Recipient = "digest",
            Purpose = SmsPurposes.Appointments,
            Granted = granted,
            Method = method,
            Notice = SmsNotice.Version,
            ObtainedUtc = Now.AddHours(obtained),
            RecordedUtc = Now.AddHours(recorded),
        };

    [Fact]
    public void OnlyAConsentFromAfterTheLastOptOutCounts()
    {
        Assert.False(ConsentRules.Covers(null, null));
        Assert.True(ConsentRules.Covers(Consent(true, -2, -2), null));
        Assert.False(ConsentRules.Covers(Consent(false, -2, -2), null));
        Assert.False(ConsentRules.Covers(Consent(true, -2, -2), Now.AddHours(-1)));
        // It was recorded later, but the person agreed before they opted out.
        Assert.False(ConsentRules.Covers(Consent(true, -2, 0), Now.AddHours(-1)));
        Assert.True(ConsentRules.Covers(Consent(true, 0, 0), Now.AddHours(-1)));
    }

    // The user can answer for texting a person who said nothing, and never for one whose last word was no.
    [Fact]
    public void ThePersonsOwnWordComesBeforeTheResponsibilityOfTheUser()
    {
        static Permission Decide(
            ConsentEntry? latest,
            ConsentEntry? said,
            int? optOut = null,
            bool responsible = true
        ) => ConsentRules.Decide(latest, said, optOut is { } hours ? Now.AddHours(hours) : null, responsible);

        var agreed = Consent(true, 0, 0);
        var refused = Consent(false, 0, 0, ConsentEntry.Spoken);
        var stopped = Consent(false, 0, 0, ConsentEntry.Reply);
        // What the user ended on the page, which the person said nothing about.
        var ended = Consent(false, 0, 0, ConsentEntry.Web);
        Assert.True(ConsentRules.IsOwnWord(agreed) && ConsentRules.IsOwnWord(refused));
        Assert.False(ConsentRules.IsOwnWord(ended));

        Assert.Equal(Permission.Consent, Decide(agreed, agreed));
        Assert.Equal(Permission.Consent, Decide(agreed, agreed, optOut: -1));
        Assert.Equal(Permission.Responsibility, Decide(null, null));
        Assert.Equal(Permission.Responsibility, Decide(ended, null));
        // They agreed to messages from an earlier number, or before the user removed them.
        Assert.Equal(Permission.Responsibility, Decide(null, agreed));
        Assert.Equal(Permission.Responsibility, Decide(ended, agreed));
        foreach (var no in new[] { refused, stopped })
        {
            Assert.Equal(Permission.Declined, Decide(no, no));
            // Also on another number, and when the user removed the person in between.
            Assert.Equal(Permission.Declined, Decide(null, no));
            Assert.Equal(Permission.Declined, Decide(ended, no));
        }
        // An opt-out ends what came before it, also when nothing else is on record.
        Assert.Equal(Permission.Declined, Decide(null, null, optOut: 0));
        Assert.Equal(Permission.Declined, Decide(agreed, agreed, optOut: 1));

        Assert.Equal(Permission.Missing, Decide(null, null, responsible: false));
        Assert.Equal(Permission.Declined, Decide(null, refused, responsible: false));
        Assert.True(
            ConsentRules.Allows(Permission.Consent) && ConsentRules.Allows(Permission.Responsibility)
        );
        Assert.False(ConsentRules.Allows(Permission.Missing) || ConsentRules.Allows(Permission.Declined));
    }

    // ---- costs and repeats ----

    [Fact]
    public void AnEstimateCountsEverySegmentWithTheFeeOfTheCarrier()
    {
        var prices = new CostRules.Prices("USD", 8_300, 8_700, 8_300, 1_150_000, 58_300);
        Assert.Equal(17_000, CostRules.Message(1, prices));
        Assert.Equal(51_000, CostRules.Message(3, prices));
        Assert.Equal(16_600, CostRules.Actual("-0.0166"));
        Assert.Equal(0, CostRules.Actual("0"));
        Assert.Null(CostRules.Actual(null));
        Assert.Null(CostRules.Actual("0,0166"));
        Assert.Null(CostRules.Actual("-100000"));
    }

    [Fact]
    public void ARefusedMessageIsOfferedAFewTimesWithGrowingPauses()
    {
        var pauses = Enumerable.Range(1, RetryRules.MaxAttempts).Select(RetryRules.AfterRefusal).ToArray();
        Assert.Null(pauses[^1]);
        Assert.Equal(pauses[..^1].Order(), pauses[..^1]);
        Assert.All(pauses[..^1], pause => Assert.True(pause >= TimeSpan.FromSeconds(30)));
        Assert.Null(RetryRules.AfterRefusal(0));
        // The looks for a lost status end by themselves, in simulation within seconds.
        Assert.Null(RetryRules.NextCheck(8, simulated: false));
        Assert.Null(RetryRules.NextCheck(6, simulated: true));
        Assert.NotNull(RetryRules.NextCheck(0, simulated: false));
        // A message that arrived is tried again for as long as it takes.
        Assert.Equal(TimeSpan.FromHours(1), RetryRules.AfterFailure(500));
    }
}
