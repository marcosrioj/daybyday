using DayByDay.Automation.Common.Domain.BusinessRules.Run;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Run;

public sealed class RunRulesTests
{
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
