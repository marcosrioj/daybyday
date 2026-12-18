using DayByDay.Automation.Common.Domain.BusinessRules.Run;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Run;

public sealed class RunRulesTests
{
    [Theory]
    [InlineData("plan", false, 2, 60)]
    [InlineData("review", true, 2, 60)]
    [InlineData("review", false, 3, 60)]
    [InlineData("review", false, null, 60)]
    [InlineData("review", false, 2, 0)]
    public void ApprovalRequiresAnUnexpiredRealReviewForTheCurrentVersion(
        string kind,
        bool simulate,
        int? currentVersion,
        int secondsRemaining
    )
    {
        var now = DateTimeOffset.UnixEpoch;
        var error = Assert.Throws<ApiErrorException>(() =>
            RunRules.ValidateApproval(
                kind,
                simulate,
                2,
                currentVersion,
                now.AddSeconds(secondsRemaining),
                now
            )
        );
        Assert.Equal(409, error.Status);
    }

    [Fact]
    public void ApprovalAndCancellationAreMutuallyExclusive()
    {
        RunRules.RequirePending("queued");
        RunRules.RequirePending("waiting_for_unlock");
        RunRules.RequireApproval("waiting_for_approval");
        Assert.Throws<ApiErrorException>(() => RunRules.RequirePending("waiting_for_approval"));
        Assert.Throws<ApiErrorException>(() => RunRules.RequireApproval("queued"));
        Assert.Throws<ApiErrorException>(() => RunRules.RequireApproval("completed"));
    }
}
