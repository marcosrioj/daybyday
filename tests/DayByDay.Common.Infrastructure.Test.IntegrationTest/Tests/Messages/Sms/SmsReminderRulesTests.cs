using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;

// When a reminder goes out: from the record, in the person's time zone, across daylight-saving time and quiet hours.
public sealed class SmsReminderRulesTests
{
    private static readonly TimeZoneInfo Toronto = LocalTime.Find("America/Toronto")!;
    private static readonly DateTimeOffset Now = Utc("2026-12-28T15:00");
    private static readonly DateTimeOffset Since = Utc("2026-12-01T00:00");

    private static DateTimeOffset Utc(string text) =>
        DateTimeOffset.Parse(text + "Z", System.Globalization.CultureInfo.InvariantCulture);

    private static ReminderRules.Settings Settings(
        int lead = 60,
        int quietFrom = 22 * 60,
        int quietTo = 8 * 60,
        int day = 9 * 60
    ) => new(lead, day, quietFrom, quietTo, Toronto);

    private static PlannerItem Event(string start, string? end = null) =>
        Item(ConversationEntry.Event) with
        {
            StartUtc = Utc(start),
            EndUtc = end == null ? null : Utc(end),
        };

    private static PlannerItem Item(string kind) =>
        new(kind, "item", "Sample", null, null, null, [], "v1", false, false, false, false, false, null);

    private static ReminderRules.Plan Next(
        PlannerItem item,
        ReminderRules.Settings? settings = null,
        DateTimeOffset? announced = null,
        DateTimeOffset? snoozed = null,
        DateTimeOffset? now = null,
        DateTimeOffset? since = null
    ) => ReminderRules.Next(item, settings ?? Settings(), since ?? Since, announced, snoozed, now ?? Now);

    [Fact]
    public void AnEventIsAnnouncedOnceBeforeItStarts()
    {
        var item = Event("2026-12-29T19:00");
        var plan = Next(item);
        Assert.Equal(Utc("2026-12-29T18:00"), plan.DueUtc);
        Assert.Equal(item.StartUtc, plan.AboutUtc);
        // After the start the message would help nobody.
        Assert.Equal(item.StartUtc, plan.ExpiresUtc);
        Assert.Equal(ReminderRules.Announced, Next(item, announced: item.StartUtc).Reason);
        Assert.Equal(ReminderRules.Past, Next(item, now: item.StartUtc).Reason);
        Assert.Equal(ReminderRules.Completed, Next(item with { Completed = true }).Reason);
    }

    [Fact]
    public void AnEditMovesTheReminder()
    {
        var item = Event("2026-12-29T19:00");
        var moved = item with { StartUtc = Utc("2026-12-30T16:00") };
        Assert.Equal(Utc("2026-12-30T15:00"), Next(moved).DueUtc);
        // Also after the first one was announced, and also when it moved to an earlier time.
        Assert.Equal(Utc("2026-12-30T15:00"), Next(moved, announced: item.StartUtc).DueUtc);
        Assert.Equal(
            Utc("2026-12-29T16:00"),
            Next(item with { StartUtc = Utc("2026-12-29T17:00") }, announced: item.StartUtc).DueUtc
        );
        Assert.Equal(ReminderRules.NoTime, Next(Item(ConversationEntry.Task)).Reason);
    }

    [Fact]
    public void AReminderThatIsTurnedOnLateComesAtOnceWhileItStillHelps()
    {
        var plan = Next(Event("2026-12-28T15:20"));
        Assert.Equal(Now, plan.DueUtc);
        Assert.Equal(ReminderRules.Past, Next(Event("2026-12-28T14:59")).Reason);
    }

    [Fact]
    public void ADateUsesTheTimeOfTheDayThatThePersonChose()
    {
        var item = Item(ConversationEntry.Task) with { Date = new(2026, 12, 30) };
        var plan = Next(item);
        // 09:00 in Toronto less one hour.
        Assert.Equal(Utc("2026-12-30T13:00"), plan.DueUtc);
        Assert.Equal(Utc("2026-12-30T14:00"), plan.AboutUtc);
        Assert.Equal(Utc("2026-12-31T05:00"), plan.ExpiresUtc);
    }

    [Fact]
    public void ATaskWithItsOwnRemindersFollowsEachOfThem()
    {
        var item = Item(ConversationEntry.Task) with
        {
            Date = new(2026, 12, 30),
            ReminderUtc = [Utc("2026-12-29T20:00"), Utc("2026-12-28T18:00"), Utc("2026-11-20T18:00")],
        };
        Assert.Equal(Utc("2026-12-28T18:00"), Next(item).DueUtc);
        Assert.Equal(Utc("2026-12-29T20:00"), Next(item, announced: Utc("2026-12-28T18:00")).DueUtc);
        Assert.Equal(ReminderRules.Announced, Next(item, announced: Utc("2026-12-29T20:00")).Reason);
        // One that was over before the person asked for reminders is not caught up.
        Assert.Equal(
            Utc("2026-12-29T20:00"),
            Next(item, now: Utc("2026-12-28T19:00"), since: Utc("2026-12-28T18:30")).DueUtc
        );
    }

    // Whoever ended the messages and agreed again later gets nothing that was put off until a time in between.
    [Fact]
    public void ASnoozeThatEndedBeforeTheConsentIsNotCaughtUp()
    {
        var item = Event("2026-12-28T19:00");
        var snoozed = Utc("2026-12-28T14:30");
        Assert.Equal(Now, Next(item, announced: item.StartUtc, snoozed: snoozed).DueUtc);
        Assert.Equal(
            ReminderRules.Announced,
            Next(item, announced: item.StartUtc, snoozed: snoozed, since: snoozed.AddMinutes(15)).Reason
        );
        // One that ends after it still comes.
        var later = Utc("2026-12-28T15:30");
        Assert.Equal(
            later,
            Next(item, announced: item.StartUtc, snoozed: later, since: snoozed.AddMinutes(15)).DueUtc
        );
    }

    [Fact]
    public void QuietHoursMoveAReminderAndNeverPastItsUse()
    {
        // 07:30 in Toronto is quiet. The end of the quiet hours is still before the start.
        Assert.Equal(Utc("2026-12-29T13:00"), Next(Event("2026-12-29T13:30")).DueUtc);
        // The start is inside the quiet hours, so it is announced on the evening before.
        Assert.Equal(Utc("2026-12-29T02:59"), Next(Event("2026-12-29T12:30")).DueUtc);
        // Nothing is left before the start.
        var late = Next(Event("2026-12-29T12:30"), now: Utc("2026-12-29T04:00"));
        Assert.Equal((null, ReminderRules.Quiet), (late.DueUtc, late.Reason));
        // Without quiet hours the lead alone counts.
        Assert.Equal(
            Utc("2026-12-29T11:30"),
            Next(Event("2026-12-29T12:30"), Settings(quietFrom: 0, quietTo: 0)).DueUtc
        );
    }

    [Fact]
    public void ASnoozeRepeatsTheSameReminderAndMovesNothing()
    {
        var item = Event("2026-12-28T17:00");
        var plan = Next(item, announced: item.StartUtc, snoozed: Now.AddMinutes(30));
        Assert.Equal(Now.AddMinutes(30), plan.DueUtc);
        Assert.Equal(item.StartUtc, plan.AboutUtc);
        // Not after the start.
        Assert.Null(Next(item, announced: item.StartUtc, snoozed: Now.AddMinutes(125)).DueUtc);
        // A date has no start, so the repeated reminder helps for some hours.
        var date = Item(ConversationEntry.Task) with { Date = new(2026, 12, 28) };
        Assert.Equal(
            Now.AddMinutes(90),
            Next(date, announced: Utc("2026-12-28T14:00"), snoozed: Now.AddMinutes(90)).DueUtc
        );
    }

    [Fact]
    public void LocalTimesFollowDaylightSavingTime()
    {
        var date = Item(ConversationEntry.Task) with { Date = new(2027, 3, 15) };
        // The clocks moved on the day before: 09:00 is 13:00 UTC now and was 14:00 UTC.
        Assert.Equal(Utc("2027-03-15T12:00"), Next(date).DueUtc);
        Assert.Equal(Utc("2027-03-12T13:00"), Next(date with { Date = new(2027, 3, 12) }).DueUtc);
        // The quiet hours of that night end at 08:00 on the wall clock, one hour earlier in UTC.
        Assert.Equal(
            Utc("2027-03-14T12:00"),
            QuietRules.End(Utc("2027-03-14T05:00"), 22 * 60, 8 * 60, Toronto)
        );
        // 02:30 does not exist on that day, so the next minute that does counts.
        Assert.Equal(Utc("2027-03-14T07:00"), QuietRules.At(new(2027, 3, 14), 150, Toronto));
        // 01:30 happens twice in the autumn, and the first one counts.
        Assert.Equal(Utc("2026-11-01T05:30"), QuietRules.At(new(2026, 11, 1), 90, Toronto));
    }

    [Theory]
    [InlineData("2026-12-29T02:59", null)]
    [InlineData("2026-12-29T03:00", "2026-12-29T13:00")]
    [InlineData("2026-12-29T12:59", "2026-12-29T13:00")]
    [InlineData("2026-12-29T13:00", null)]
    public void QuietHoursCrossMidnight(string instant, string? end) =>
        Assert.Equal(end == null ? null : Utc(end), QuietRules.End(Utc(instant), 22 * 60, 8 * 60, Toronto));

    [Fact]
    public void QuietHoursInsideADayAndNoneAtAll()
    {
        Assert.Equal(Utc("2026-12-29T18:00"), QuietRules.End(Utc("2026-12-29T17:30"), 720, 780, Toronto));
        Assert.Null(QuietRules.End(Utc("2026-12-29T18:00"), 720, 780, Toronto));
        Assert.Null(QuietRules.End(Utc("2026-12-29T05:00"), 0, 0, Toronto));
        Assert.Equal("22:05", ClockRules.Write(ClockRules.Read("22:05")!.Value));
        Assert.Null(ClockRules.Read("25:00"));
        Assert.Null(ClockRules.Read("8:00"));
        Assert.Null(ClockRules.Read(null));
    }
}
