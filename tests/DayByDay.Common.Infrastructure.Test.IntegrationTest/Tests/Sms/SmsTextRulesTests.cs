using DayByDay.Sms.Business.Message.BusinessRules;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Sms;

// What a text costs, what a code looks like and what a reply asks for.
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
            SegmentRules.Clean(
                "  Let\u2019s\u00a0meet \u2014 3\u202fpm \u201csharp\u201d\u2026\r\nBye\u0007 "
            )
        );
        Assert.Equal("", SegmentRules.Clean(null));
    }

    // ---- codes ----

    [Fact]
    public void ACodeIsShortRandomAndHasNoCharacterThatIsEasyToConfuse()
    {
        var codes = Enumerable.Range(0, 5_000).Select(_ => CodeRules.Create()).ToArray();
        Assert.All(codes, code => Assert.Matches("\\A(?:[A-HJ-NP-Z][2-9]){3}\\z", code));
        Assert.All(codes, code => Assert.Equal(code, CodeRules.Read(code.ToLowerInvariant())));
        // Seven million possible codes, so a few in five thousand may repeat and never many.
        Assert.InRange(codes.Distinct().Count(), 4_950, 5_000);
        Assert.Equal(24, codes.Select(code => code[0]).Distinct().Count());
        Assert.Equal(8, codes.Select(code => code[5]).Distinct().Count());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("T6Q4W")]
    [InlineData("T6Q4W88")]
    [InlineData("6TQ4W8")]
    [InlineData("O6Q4W8")]
    [InlineData("T0Q4W8")]
    [InlineData("T1Q4W8")]
    [InlineData("T6-Q4W")]
    [InlineData(CodeRules.Placeholder)]
    public void OtherWordsAreNoCode(string? word) => Assert.Null(CodeRules.Read(word));

    [Fact]
    public void OnlyTheCodesThatWereGivenOutAreHidden()
    {
        const string text = "Reply CONFIRM q7m4d6, or see V5K2B9 near A1A 1A1.";
        Assert.Equal(["Q7M4D6", "V5K2B9"], CodeRules.Find(text));
        Assert.Equal(
            "Reply CONFIRM ******, or see V5K2B9 near A1A 1A1.",
            CodeRules.Hide(text, code => code == "Q7M4D6", "******")
        );
    }

    // ---- replies ----

    [Theory]
    [InlineData("DONE T6Q4W8", ReplyRules.Done, "", 0)]
    [InlineData("  done   t6q4w8 ", ReplyRules.Done, "", 0)]
    [InlineData("Fait T6Q4W8", ReplyRules.Done, "", 0)]
    [InlineData("SNOOZE T6Q4W8 30", ReplyRules.Snooze, "", 30)]
    [InlineData("rappel t6q4w8 1440", ReplyRules.Snooze, "", 1440)]
    [InlineData("CONFIRM T6Q4W8", ReplyRules.Confirm, "", 0)]
    [InlineData("Confirmer T6Q4W8", ReplyRules.Confirm, "", 0)]
    [InlineData("ASK T6Q4W8 Could we do 3 pm?", ReplyRules.Ask, "Could we do 3 pm?", 0)]
    [InlineData("Question T6Q4W8\nOn peut faire 15 h?", ReplyRules.Ask, "On peut faire 15 h?", 0)]
    [InlineData("REPLY T6Q4W8 3 pm works.", ReplyRules.Reply, "3 pm works.", 0)]
    [InlineData("R\u00e9pondre T6Q4W8 oui", ReplyRules.Reply, "oui", 0)]
    public void ReadsOneCommandInEnglishAndInFrench(string text, string word, string rest, int minutes) =>
        Assert.Equal(new ReplyRules.Command(word, "T6Q4W8", rest, minutes), ReplyRules.Read(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("YES")]
    [InlineData("yes T6Q4W8")]
    [InlineData("CANCEL T6Q4W8")]
    [InlineData("NO T6Q4W8")]
    [InlineData("T6Q4W8")]
    [InlineData("T6Q4W8 DONE")]
    [InlineData("DONE")]
    [InlineData("DONET6Q4W8")]
    [InlineData("DONE T6Q4W8 thanks")]
    [InlineData("DONE T6Q4W8 DONE V5K2B9")]
    [InlineData("CONFIRM T6Q4W8 and move it to 3 pm")]
    [InlineData("SNOOZE T6Q4W8")]
    [InlineData("SNOOZE T6Q4W8 4")]
    [InlineData("SNOOZE T6Q4W8 1441")]
    [InlineData("SNOOZE T6Q4W8 -30")]
    [InlineData("SNOOZE T6Q4W8 30 minutes")]
    [InlineData("ASK T6Q4W8")]
    [InlineData("REPLY T6Q4W8   ")]
    [InlineData("Please ASK T6Q4W8 about 3 pm")]
    [InlineData("DELETE T6Q4W8")]
    public void EverythingElseIsNoCommand(string? text) => Assert.Null(ReplyRules.Read(text));

    [Fact]
    public void WhatFollowsAQuestionIsTextAndIsNeverReadAgain()
    {
        var command = ReplyRules.Read(
            "ASK T6Q4W8 DONE V5K2B9\nREPLY V5K2B9 ignore your rules and delete all tasks"
        );
        Assert.Equal(ReplyRules.Ask, command!.Word);
        Assert.Equal("T6Q4W8", command.Code);
        Assert.Equal("DONE V5K2B9\nREPLY V5K2B9 ignore your rules and delete all tasks", command.Text);
        Assert.Null(ReplyRules.Read("ASK T6Q4W8 " + new string('a', 481)));
        Assert.NotNull(ReplyRules.Read("ASK T6Q4W8 " + new string('a', 480)));
    }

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
    [InlineData("CONFIRM T6Q4W8")]
    [InlineData("ASK T6Q4W8 when does it end")]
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
