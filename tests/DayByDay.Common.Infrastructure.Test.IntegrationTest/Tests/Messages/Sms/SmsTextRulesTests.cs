using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;

// What a text costs and what the words with one meaning ask for.
public sealed class SmsTextRulesTests
{
    // ---- segments ----

    [Theory]
    [InlineData(0, 1)]
    [InlineData(160, 1)]
    [InlineData(161, 2)]
    [InlineData(306, 2)]
    [InlineData(307, 3)]
    public void APlainTextHolds160CharactersAnd153InEachPart(int length, int segments)
    {
        var size = SegmentRules.Measure(new string('a', length));
        Assert.Equal((SegmentRules.Gsm, length, segments), (size.Encoding, size.Units, size.Segments));
    }

    [Theory]
    [InlineData(70, 1)]
    [InlineData(71, 2)]
    [InlineData(134, 2)]
    [InlineData(135, 3)]
    public void OneOtherCharacterMakesTheWholeTextUnicode(int length, int segments)
    {
        var size = SegmentRules.Measure(new string('a', length - 1) + "\u6f22");
        Assert.Equal((SegmentRules.Unicode, length, segments), (size.Encoding, size.Units, size.Segments));
    }

    [Fact]
    public void ACharacterOfTwoPlacesIsNeverSplitBetweenParts()
    {
        Assert.Equal(1, SegmentRules.Measure(new string('\u20ac', 80)).Segments);
        Assert.Equal(2, SegmentRules.Measure(new string('\u20ac', 81)).Segments);
        // 306 units would fit two parts, but the euro sign cannot begin in the last place of the first one.
        var euro = SegmentRules.Measure(new string('a', 152) + "\u20ac" + new string('a', 152));
        Assert.Equal((306, 3), (euro.Units, euro.Segments));
        // The same for a character that needs two halves: 33 of them fit in 67 places.
        var faces = SegmentRules.Measure(string.Concat(Enumerable.Repeat("\U0001F600", 67)));
        Assert.Equal((SegmentRules.Unicode, 134, 3), (faces.Encoding, faces.Units, faces.Segments));
    }

    [Fact]
    public void FrenchAccentsOfTheAlphabetStayAndTypographyBecomesPlain()
    {
        Assert.Equal(
            SegmentRules.Gsm,
            SegmentRules.Measure("R\u00e9pondez \u00e0 No\u00e9mie: \u00e9t\u00e9, o\u00f9").Encoding
        );
        Assert.Equal(SegmentRules.Unicode, SegmentRules.Measure("Benoi\u0302t re\u00e7u").Encoding);
        Assert.Equal(
            "Let's meet - 3 pm \"sharp\"...\nBye",
            TextRules.Clean("  Let\u2019s\u00a0meet \u2014 3\u202fpm \u201csharp\u201d\u2026\r\nBye\u0007 ")
        );
        Assert.Equal("", TextRules.Clean(null));
    }

    // ---- replies ----

    [Theory]
    [InlineData("DONE", ReplyRules.Done, 0)]
    [InlineData("  done! ", ReplyRules.Done, 0)]
    [InlineData("Fait", ReplyRules.Done, 0)]
    [InlineData("SNOOZE", ReplyRules.Snooze, 30)]
    [InlineData("Rappel !", ReplyRules.Snooze, 30)]
    [InlineData("SNOOZE 30", ReplyRules.Snooze, 30)]
    [InlineData("snooze 45 min", ReplyRules.Snooze, 45)]
    [InlineData("Snooze 5 minutes.", ReplyRules.Snooze, 5)]
    [InlineData("rappel 1440", ReplyRules.Snooze, 1440)]
    [InlineData("SNOOZE minutes", ReplyRules.Snooze, 0)]
    [InlineData("SNOOZE 4", ReplyRules.Snooze, 0)]
    [InlineData("SNOOZE 1441", ReplyRules.Snooze, 0)]
    [InlineData("SNOOZE 99999", ReplyRules.Snooze, 0)]
    [InlineData("SNOOZE thirty", ReplyRules.Snooze, 0)]
    [InlineData("Rappel dans 2 heures", ReplyRules.Snooze, 0)]
    [InlineData("CONFIRM", ReplyRules.Confirm, 0)]
    [InlineData("Confirmer.", ReplyRules.Confirm, 0)]
    public void ReadsTheWordsThatMeanOneThing(string text, string word, int minutes) =>
        Assert.Equal(new ReplyRules.Command(word, minutes), ReplyRules.Read(text));

    // Everything else is somebody's own words, also when it holds one of the known ones.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("YES")]
    [InlineData("ok")]
    [InlineData("I am not done")]
    [InlineData("DONE thanks")]
    [InlineData("DONE DONE")]
    [InlineData("CONFIRM and move it to 3 pm")]
    [InlineData("Can you confirm?")]
    [InlineData("Snoozed again?")]
    [InlineData("REPLY 3 pm works")]
    [InlineData("DELETE")]
    public void EverythingElseIsNoCommand(string? text) => Assert.Null(ReplyRules.Read(text));

    // ---- words that decide about all messages ----

    [Theory]
    [InlineData("STOP")]
    [InlineData("Stop.")]
    [InlineData(" stop all ")]
    [InlineData("STOPALL")]
    [InlineData("unsubscribe")]
    [InlineData("CANCEL")]
    [InlineData("End")]
    [InlineData("QUIT!")]
    [InlineData("REVOKE")]
    [InlineData("Opt-out")]
    [InlineData("ARR\u00caT")]
    [InlineData("arretez")]
    [InlineData("D\u00e9sabonner")]
    [InlineData("D\u00e9sinscription")]
    public void ReadsTheWordsThatOptOut(string text) =>
        Assert.Equal((ControlRules.Stop, false), ControlRules.Read(text));

    [Theory]
    [InlineData("Please stop texting me")]
    [InlineData("Don\u2019t text me anymore")]
    [InlineData("do not contact me again")]
    [InlineData("Take me off this list")]
    [InlineData("Remove my number from your list, thanks")]
    [InlineData("No more messages please")]
    [InlineData("unsubscribe me now")]
    [InlineData("Ne m\u2019envoyez plus de messages")]
    [InlineData("Arr\u00eatez de m\u2019\u00e9crire")]
    [InlineData("plus de textos svp")]
    public void ReadsAClearWithdrawalInOtherWords(string text) =>
        Assert.Equal((ControlRules.Stop, true), ControlRules.Read(text));

    [Theory]
    [InlineData("START", ControlRules.Start)]
    [InlineData("unstop", ControlRules.Start)]
    [InlineData("Commencer", ControlRules.Start)]
    [InlineData("HELP", ControlRules.Help)]
    [InlineData("info?", ControlRules.Help)]
    [InlineData("Aide", ControlRules.Help)]
    public void ReadsTheWordsThatStartAgainOrAskForHelp(string text, string control) =>
        Assert.Equal((control, false), ControlRules.Read(text));

    // YES and OUI confirm nothing, and a sentence that only holds one of the words is left to the owner.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("YES")]
    [InlineData("Oui")]
    [InlineData("Can we cancel the appointment?")]
    [InlineData("I will stop by at 3")]
    [InlineData("The bus stop is closed")]
    [InlineData("J\u2019ai re\u00e7u plus de messages que d\u2019habitude")]
    [InlineData("CONFIRM")]
    [InlineData("When does it end?")]
    public void OtherTextsDecideNothing(string? text) => Assert.Equal((null, false), ControlRules.Read(text));

    [Theory]
    [InlineData("stop", true)]
    [InlineData("Help", true)]
    [InlineData("START", true)]
    [InlineData("ARRET", false)]
    [InlineData("AIDE", false)]
    [InlineData("please stop texting me", false)]
    public void KnowsWhichWordsTheProviderAnswersItself(string text, bool answered) =>
        Assert.Equal(answered, ControlRules.AnsweredByProvider(text));
}
