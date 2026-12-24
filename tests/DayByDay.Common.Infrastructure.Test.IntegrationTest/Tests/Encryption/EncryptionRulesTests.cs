using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Encryption;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Encryption;

public sealed class EncryptionRulesTests
{
    private static DateTimeOffset At(string value) =>
        DateTimeOffset.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("2026-12-24T10:00:00Z", "2027-01-24T10:00:00Z")]
    [InlineData("2027-01-31T10:00:00Z", "2027-02-28T10:00:00Z")]
    [InlineData("2028-01-31T10:00:00Z", "2028-02-29T10:00:00Z")]
    public void AKeyChangesAgainAfterOneMonthToTheMinute(string changed, string next)
    {
        var again = At(next);
        Assert.Equal(again, EncryptionRules.NextChange(At(changed), again.AddTicks(-1)));
        var early = Assert.Throws<ApiErrorException>(() =>
            EncryptionRules.CheckInterval(At(changed), again.AddTicks(-1))
        );
        Assert.Equal(("key_change_too_soon", 409), (early.Message, early.Status));

        Assert.Null(EncryptionRules.NextChange(At(changed), again));
        EncryptionRules.CheckInterval(At(changed), again);
    }

    // The key that came with a new account, or no key at all.
    [Fact]
    public void AUserWhoNeverChangedTheirKeyMayDoItNow()
    {
        var now = At("2026-12-24T10:00:00Z");
        Assert.Null(EncryptionRules.NextChange(null, now));
        EncryptionRules.CheckInterval(null, now);
    }
}
