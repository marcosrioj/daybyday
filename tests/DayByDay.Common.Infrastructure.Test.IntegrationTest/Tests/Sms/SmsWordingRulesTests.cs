using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Sms.Business.Message.BusinessRules;
using DayByDay.Sms.Business.Message.Items;
using DayByDay.Sms.Common.Persistence.Entities;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Sms;

// The exact words that reach a phone.
public sealed class SmsWordingRulesTests
{
    private const string Code = "T6Q4W8";
    private static readonly TimeZoneInfo Toronto = LocalTime.Find("America/Toronto")!;

    private static readonly SmsItem Visit = new(
        ConversationEntry.Event,
        "event1",
        "Dentist, Dr. Sample",
        new DateTimeOffset(2026, 12, 29, 20, 30, 0, TimeSpan.Zero),
        null,
        null,
        [],
        "v1",
        false,
        false,
        false,
        false,
        false,
        null
    );

    private static readonly SmsItem Chore = Visit with
    {
        Kind = ConversationEntry.Task,
        Title = "Renew the passport",
        StartUtc = null,
        Date = new(2026, 12, 30),
    };

    private static string Reminder(
        SmsItem item,
        bool title = false,
        bool done = false,
        bool commands = true,
        bool introduce = false
    ) => WordingRules.Reminder(item, Toronto, Code, title, done, commands, introduce);

    [Fact]
    public void AReminderIsDiscreetUnlessThePersonChoseTitles()
    {
        Assert.Equal(
            "DayByDay reminder: an event on Tue, Dec 29, 3:30 pm. Text back SNOOZE T6Q4W8 30."
                + " Reply STOP to opt out, HELP for help.",
            Reminder(Visit, introduce: true)
        );
        Assert.Equal(
            "DayByDay reminder: a task for Wed, Dec 30. Text back DONE T6Q4W8, or SNOOZE T6Q4W8 30.",
            Reminder(Chore, done: true)
        );
        Assert.Equal(
            "DayByDay reminder: Dentist, Dr. Sample - Tue, Dec 29, 3:30 pm.",
            Reminder(Visit, title: true, commands: false)
        );
        Assert.Equal("DayByDay reminder: a task.", Reminder(Chore with { Date = null }, commands: false));
        Assert.Equal(
            "DayByDay reminder: Renew the passport.",
            Reminder(Chore with { Date = null }, title: true, commands: false)
        );
    }

    private static string Invitation(SmsItem item, string text, bool title, string language) =>
        WordingRules.Invitation(item, Toronto, "Ana Sample", text, Code, title, language);

    [Fact]
    public void AnInvitationSaysWhoWritesAboutWhatHowToAnswerAndHowToStop()
    {
        Assert.Equal(
            "Ana Sample via DayByDay: your appointment: Tue, Dec 29, 3:30 pm (Toronto). Please bring the form."
                + " Reply CONFIRM T6Q4W8, or ASK T6Q4W8 and your question. Reply STOP to opt out, HELP for help.",
            Invitation(Visit, "Please bring the form", false, WordingRules.English)
        );
        Assert.Equal(
            "Ana Sample via DayByDay: votre rendez-vous \"Dentist, Dr. Sample\": mar. 29 d\u00e9c., 15 h 30 (Toronto)."
                + " Merci! R\u00e9pondez CONFIRMER T6Q4W8, ou QUESTION T6Q4W8 et votre question."
                + " ARRET pour ne plus recevoir de messages, AIDE pour de l'aide.",
            Invitation(Visit, "Merci!", true, WordingRules.French)
        );
    }

    [Fact]
    public void AnItemWithoutADateLeavesNoEmptyPlace()
    {
        var item = Chore with { Date = null };
        Assert.StartsWith(
            "Ana Sample via DayByDay: your appointment. Reply CONFIRM",
            Invitation(item, "", false, WordingRules.English)
        );
        Assert.StartsWith(
            "Ana Sample via DayByDay: votre rendez-vous \"Renew the passport\". R\u00e9pondez CONFIRMER",
            Invitation(item, "", true, WordingRules.French)
        );
        // A date without a time names no clock.
        Assert.StartsWith(
            "Ana Sample via DayByDay: your appointment: Wed, Dec 30. Reply",
            Invitation(Chore, "", false, WordingRules.English)
        );
    }

    [Fact]
    public void ALaterMessageIsShorterAndOffersOnlyWhatIsLeft()
    {
        Assert.Equal(
            "Ana Sample: 3 pm works. Reply CONFIRM T6Q4W8, or ASK T6Q4W8 and your question.",
            WordingRules.Message("Ana Sample", "3 pm works", Code, false, false, WordingRules.English)
        );
        Assert.Equal(
            "Ana Sample: See you then! Reply ASK T6Q4W8 and your question. Reply STOP to opt out, HELP for help.",
            WordingRules.Message("Ana Sample", "See you then!", Code, true, true, WordingRules.English)
        );
        Assert.Equal(
            "Ana Sample: Oui. R\u00e9pondez QUESTION T6Q4W8 et votre question.",
            WordingRules.Message("Ana Sample", "Oui", Code, true, false, WordingRules.French)
        );
    }

    private static string Notification(string? question, bool preview, string? code) =>
        WordingRules.Notification(
            Visit,
            Toronto,
            "Sam Guest",
            question,
            question != null,
            preview,
            code,
            introduce: false
        );

    [Fact]
    public void TheOwnerLearnsThatSomeoneAnsweredAndReadsTheWordsOnlyWhenTheyChoseThat()
    {
        Assert.Equal(
            "DayByDay: a participant asked about Tue, Dec 29, 3:30 pm. Text back REPLY T6Q4W8 and your answer, or open DayByDay.",
            Notification("Could we do 4 pm?", false, Code)
        );
        Assert.Equal(
            "DayByDay: Sam Guest asked about Tue, Dec 29, 3:30 pm. \"Could we do 4 pm?\" Open DayByDay to answer.",
            Notification("Could we do 4 pm?", true, null)
        );
        Assert.Equal(
            "DayByDay: a participant confirmed Tue, Dec 29, 3:30 pm.",
            Notification(null, false, null)
        );
    }

    [Fact]
    public void ALongTextIsCutAtAWordAndNeverInsideACharacter()
    {
        var text = Reminder(
            Visit with
            {
                Title = string.Join(' ', Enumerable.Repeat("appointment", 12)),
            },
            title: true
        );
        Assert.Contains("appointment... - Tue", text);
        // The cut would fall between the two halves of a character, and half of one cannot be encoded.
        for (var length = 40; length <= 70; length++)
        {
            var title = new string('a', length) + string.Concat(Enumerable.Repeat("\U0001F600", 40));
            var cut = Reminder(Visit with { Title = title }, title: true);
            Assert.True(cut.Length < title.Length + 100);
            Assert.NotEmpty(new System.Text.UTF8Encoding(false, true).GetBytes(cut));
        }
        // More than one line would look like more than one message.
        Assert.StartsWith(
            "DayByDay reminder: First line second line - Tue",
            Reminder(Visit with { Title = "First line\r\n\tsecond   line" }, title: true)
        );
    }

    // One accent outside the alphabet would more than double the cost of a message.
    [Fact]
    public void NoWordOfDayByDayMakesAMessageUnicode()
    {
        string[] texts =
        [
            Reminder(Visit, done: true, introduce: true),
            Invitation(Visit, "", false, WordingRules.English),
            Invitation(Visit, "", false, WordingRules.French),
            WordingRules.Message("Ana", "Ok", Code, false, true, WordingRules.French),
            WordingRules.Goodbye(WordingRules.English),
            WordingRules.Goodbye(WordingRules.French),
            WordingRules.Help("Ana", WordingRules.English),
            WordingRules.Help("Ana", WordingRules.French),
            Notification("Ok?", true, Code),
            .. Enumerable
                .Range(1, 12)
                .Select(month =>
                    WordingRules.When(Chore with { Date = new(2027, month, 1) }, Toronto, WordingRules.French)
                ),
        ];
        Assert.All(texts, text => Assert.Equal(SegmentRules.Gsm, SegmentRules.Measure(text).Encoding));
        Assert.All(texts, text => Assert.DoesNotContain("http", text));
        // An answer to an opt-out asks for nothing and fits in one segment.
        Assert.Equal(1, SegmentRules.Measure(WordingRules.Goodbye(WordingRules.English)).Segments);
        Assert.Equal(1, SegmentRules.Measure(WordingRules.Goodbye(WordingRules.French)).Segments);
    }

    [Theory]
    [InlineData("2026-12-29T05:05:00Z", "Tue, Dec 29, 12:05 am", "mar. 29 d\u00e9c., 0 h 05")]
    [InlineData("2026-12-29T17:00:00Z", "Tue, Dec 29, 12:00 pm", "mar. 29 d\u00e9c., 12 h 00")]
    [InlineData("2027-07-01T13:15:00Z", "Thu, Jul 1, 9:15 am", "jeu. 1 juill., 9 h 15")]
    public void ATimeIsWrittenInTheZoneOfTheSender(string instant, string english, string french)
    {
        var item = Visit with
        {
            StartUtc = DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture),
        };
        Assert.Equal(english, WordingRules.When(item, Toronto, WordingRules.English));
        Assert.Equal(french, WordingRules.When(item, Toronto, WordingRules.French));
    }
}
