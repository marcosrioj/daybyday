using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Routine;

public sealed class TimelineTests
{
    [Theory]
    [InlineData("0 0 30 2 *")]
    [InlineData("invalid")]
    [InlineData("* * * * * *")]
    public void CronRejectsInvalidOrUnreachable(string value) =>
        Assert.Throws<ApiErrorException>(() => Timeline.Preview(value, "UTC", DateTimeOffset.UnixEpoch));

    [Fact]
    public void DSTGapMovesToFirstValidMinuteAndFoldDoesNotDoubleFire()
    {
        var zone = "America/New_York";
        var spring = Timeline.Preview("30 2 * * *", zone, new(2025, 3, 9, 4, 0, 0, TimeSpan.Zero));
        Assert.Equal(new DateTimeOffset(2025, 3, 9, 7, 0, 0, TimeSpan.Zero), spring.First());
        var fall = Timeline.Preview("30 1 * * *", zone, new(2025, 11, 2, 4, 0, 0, TimeSpan.Zero));
        Assert.Equal(5, fall.Length);
        Assert.Equal(25, (fall[1] - fall[0]).TotalHours);
    }
}
