using DayByDay.Automation.Common.Domain.BusinessRules.Run;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Run;

public sealed class RunRulesTests
{
    [Fact]
    public void RoutinesCountTheEarlierOfScheduleAndDeadlineOnce()
    {
        var today = new DateOnly(2026, 12, 18);
        var tomorrow = today.AddDays(1);
        Assert.Null(RunRules.ActionDate(null, null));
        Assert.Equal(today, RunRules.ActionDate(today, null));
        Assert.Equal(today, RunRules.ActionDate(null, today));
        Assert.Equal(today, RunRules.ActionDate(tomorrow, today));
        Assert.Equal(today, RunRules.ActionDate(today, tomorrow));
    }

    [Fact]
    public void QueuedRunCanBeProcessed() => RunRules.RequirePending("queued");

    [Theory]
    [InlineData("completed")]
    [InlineData("cancelled")]
    [InlineData("failed")]
    public void TerminalRunsCannotBeProcessedAgain(string status)
    {
        Assert.Throws<ApiErrorException>(() => RunRules.RequirePending(status));
    }
}
