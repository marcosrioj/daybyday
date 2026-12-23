using DayByDay.Security.Business.Session.Activity.Commands.RecordChanges;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Activity;

public sealed class ChangeLogDeadlineTests
{
    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 5)]
    [InlineData(5_000, 6)]
    [InlineData(33_335, 11.667)]
    [InlineData(100_000, 25)]
    [InlineData(10_000_000, 120)]
    public void TheDeadlineGrowsWithTheNumberOfEntriesAndStopsAtTwoMinutes(int targets, double seconds) =>
        Assert.Equal(seconds, RecordChangesCommandHandler.Deadline(targets).TotalSeconds, 0.001);

    [Fact]
    public void AnOrdinaryChangeKeepsTheOriginalFiveSecondsPlusLessThanASecondPerThousandTargets()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), RecordChangesCommandHandler.Deadline(0));
        Assert.True(RecordChangesCommandHandler.Deadline(100) < TimeSpan.FromSeconds(5.1));
    }
}
