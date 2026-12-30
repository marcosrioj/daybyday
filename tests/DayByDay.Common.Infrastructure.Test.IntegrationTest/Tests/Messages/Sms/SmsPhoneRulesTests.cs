using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;

public sealed class SmsPhoneRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 28);

    [Theory]
    [InlineData("+1 604 555 0142", "+16045550142")]
    [InlineData("(604) 555-0142", "+16045550142")]
    [InlineData("1.604.555.0142", "+16045550142")]
    [InlineData(" 6045550142 ", "+16045550142")]
    [InlineData("+44 20 7946 0018", "+442079460018")]
    public void ReadsANumberAsAPersonWritesIt(string typed, string expected) =>
        Assert.Equal(expected, PhoneRules.Normalize(typed));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("555-0142")]
    [InlineData("604-555-0142 ext 2")]
    [InlineData("604-555-CALL")]
    [InlineData("442079460018")]
    [InlineData("+1 604 555 0142; +1 416 555 0143")]
    [InlineData("604\u0665\u0665\u06650142")]
    [InlineData("+1604555014260455501426")]
    public void ReadsNothingElseAsANumber(string? typed) => Assert.Null(PhoneRules.Normalize(typed));

    [Theory]
    [InlineData("+16045550142")]
    [InlineData("+15145550142")]
    [InlineData("+18675550142")]
    [InlineData("+19025550142")]
    public void KnowsTheAreaCodesOfCanada(string number) =>
        Assert.Equal(PhoneRules.Canada, PhoneRules.Country(number, Today));

    // They all begin with +1, so the prefix alone would let them through.
    [Theory]
    [InlineData("+12125550142")]
    [InlineData("+18765550142")]
    [InlineData("+17875550142")]
    [InlineData("+18005550142")]
    [InlineData("+19005550142")]
    [InlineData("+16001555014")]
    [InlineData("+16041550142")]
    [InlineData("+16040550142")]
    [InlineData("+1604555014")]
    [InlineData("+442079460018")]
    [InlineData(null)]
    public void TellsOtherNumbersWithTheSamePrefixApart(string? number) =>
        Assert.Null(PhoneRules.Country(number, Today));

    [Fact]
    public void AnAreaCodeCountsFromTheDayItComesIntoService()
    {
        Assert.Null(PhoneRules.Country("+12735550142", new(2027, 2, 26)));
        Assert.Equal(PhoneRules.Canada, PhoneRules.Country("+12735550142", new(2027, 2, 27)));
    }

    [Theory]
    [InlineData("+16045550100", true)]
    [InlineData("+15145550199", true)]
    [InlineData("+16045550099", false)]
    [InlineData("+16045550200", false)]
    [InlineData("+16041550142", false)]
    [InlineData("+442079460018", false)]
    public void OnlyTheReservedNumbersAreFictional(string number, bool fictional) =>
        Assert.Equal(fictional, PhoneRules.IsFictional(number));

    [Fact]
    public void AMaskKeepsTheLastFourDigits()
    {
        Assert.Equal("+1 \u2022\u2022\u2022 \u2022\u2022\u2022 0142", PhoneRules.Mask("+16045550142"));
        Assert.DoesNotContain("604", PhoneRules.Mask("+16045550142"));
        // A number of another country says nothing about its length. A short code or the name of a company is no secret.
        Assert.Equal("\u2022\u2022\u2022 \u2022\u2022\u2022 0018", PhoneRules.Mask("+442079460018"));
        Assert.Equal("22395", PhoneRules.Mask("22395"));
        Assert.Equal("ParcelCo", PhoneRules.Mask("ParcelCo"));
    }
}
