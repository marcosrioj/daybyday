using DayByDay.Planning.Business.TaskItem.BusinessRules;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Planning;

public sealed class MeetingLinksTests
{
    [Theory]
    [InlineData("https://meet.google.com/abc-defg-hij")]
    [InlineData("https://meet.google.com/lookup/sample")]
    [InlineData("https://zoom.us/j/5551234567")]
    [InlineData("https://company.zoom.us/my/ana.lee")]
    [InlineData("https://company.zoomgov.com/j/5551234567?pwd=sample")]
    [InlineData("https://teams.microsoft.com/l/meetup-join/19%3ameeting_x%40thread.v2/0?context=%7b%7d&a=1")]
    [InlineData("https://teams.live.com/meet/5551234567?p=sample")]
    [InlineData("https://company.webex.com/meet/ana.lee")]
    [InlineData("https://company.webex.com/company/j.php?MTID=m1")]
    [InlineData("https://meet.goto.com/555123456")]
    [InlineData("https://global.gotomeeting.com/join/555123456")]
    [InlineData("https://meet.jit.si/SampleRoom")]
    public void AJoinPageIsFoundInAnyText(string link)
    {
        Assert.Equal(link, MeetingLinks.Find($"Room 4, {link}."));
        Assert.Equal(link, MeetingLinks.Find($"[Join]({link})"));
        Assert.Equal(link, MeetingLinks.Find($"<a href=\"{link.Replace("&", "&amp;")}\">Join</a>"));
        // The first text, and the first link in it, wins.
        Assert.Equal(
            link,
            MeetingLinks.Find(null, $"Agenda\n<{link}>\nhttps://zoom.us/j/1", "https://zoom.us/j/2")
        );
        // A redirect of Google or of a mail filter gives way to the address inside it.
        Assert.Equal(
            link,
            MeetingLinks.Find($"https://filter.example.test/?url={Uri.EscapeDataString(link)}&data=1")
        );
    }

    [Fact]
    public void ARedirectThatLeavesTheAddressAsItIsAddsNothingToIt() =>
        Assert.Equal(
            "https://zoom.us/j/5551234567",
            MeetingLinks.Find(
                "<a href=\"https://www.google.com/url?q=https://zoom.us/j/5551234567&amp;sa=D\">Join</a>"
            )
        );

    [Theory]
    [InlineData("http://zoom.us/j/1")]
    [InlineData("zoom.us/j/1")]
    [InlineData("https://zoom.us/pricing")]
    [InlineData("https://zoom.us.example.test/j/1")]
    [InlineData("https://notzoom.us/j/1")]
    [InlineData("https://ana@zoom.us/j/1")]
    [InlineData("https://meet.google.com/")]
    [InlineData("https://teams.microsoft.com/l/channel/1")]
    [InlineData("https://maps.example.test/office")]
    [InlineData("")]
    public void AnythingElseStaysInTheText(string text) => Assert.Null(MeetingLinks.Find(text));
}
