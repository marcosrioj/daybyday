using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.BusinessRules;
using DayByDay.Messages.Business.Conversation.Items;
using DayByDay.Messages.Business.Conversation.Sms.BusinessRules;
using DayByDay.Messages.Common.Persistence.Entities;
using DayByDay.Models.Messages.Constants;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Messages.Sms;

// The exact words that reach a phone.
public sealed class SmsWordingRulesTests
{
    private static readonly TimeZoneInfo Toronto = LocalTime.Find("America/Toronto")!;

    private static readonly PlannerItem Visit = new(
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

    private static readonly PlannerItem Chore = Visit with
    {
        Kind = ConversationEntry.Task,
        Title = "Renew the passport",
        StartUtc = null,
        Date = new(2026, 12, 30),
    };

    private static string Reminder(
        PlannerItem item,
        bool title = false,
        bool done = false,
        bool commands = true,
        bool introduce = false
    ) => WordingRules.Reminder(item, Toronto, title, done, commands, introduce);

    [Fact]
    public void AReminderIsDiscreetUnlessThePersonChoseTitles()
    {
        Assert.Equal(
            "DayByDay reminder: an event on Tue, Dec 29, 3:30 pm. Reply SNOOZE 30. Reply STOP to opt out.",
            Reminder(Visit, introduce: true)
        );
        Assert.Equal(
            "DayByDay reminder: a task for Wed, Dec 30. Reply DONE, or SNOOZE 30.",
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

    private static string Invitation(
        PlannerItem item,
        string text,
        bool title,
        string language,
        bool introduce = false
    ) => WordingRules.Invitation(item, Toronto, "Ana Sample", text, title, introduce, language);

    [Fact]
    public void AnInvitationSaysWhoWritesAboutWhatHowToAnswerAndTheFirstOneHowToStop()
    {
        Assert.Equal(
            "Ana Sample: your appointment: Tue, Dec 29, 3:30 pm (Toronto). Please bring the form."
                + " Reply CONFIRM, or write your question. Reply STOP to opt out.",
            Invitation(Visit, "Please bring the form", false, WordingRules.English, introduce: true)
        );
        Assert.Equal(
            "Ana Sample: your appointment: Tue, Dec 29, 3:30 pm (Toronto)."
                + " Reply CONFIRM, or write your question.",
            Invitation(Visit, "", false, WordingRules.English)
        );
        Assert.Equal(
            "Ana Sample: votre rendez-vous \"Dentist, Dr. Sample\": mar. 29 d\u00e9c., 15 h 30 (Toronto)."
                + " Merci! R\u00e9pondez CONFIRMER, ou \u00e9crivez votre question."
                + " ARRET pour ne plus recevoir de messages.",
            Invitation(Visit, "Merci!", true, WordingRules.French, introduce: true)
        );
    }

    [Fact]
    public void AnItemWithoutADateLeavesNoEmptyPlace()
    {
        var item = Chore with { Date = null };
        Assert.StartsWith(
            "Ana Sample: your appointment. Reply CONFIRM",
            Invitation(item, "", false, WordingRules.English)
        );
        Assert.StartsWith(
            "Ana Sample: votre rendez-vous \"Renew the passport\". R\u00e9pondez CONFIRMER",
            Invitation(item, "", true, WordingRules.French)
        );
        // A date without a time names no clock.
        Assert.StartsWith(
            "Ana Sample: your appointment: Wed, Dec 30. Reply",
            Invitation(Chore, "", false, WordingRules.English)
        );
    }

    // Any other message is what the user wrote after their name. Only the first one to a phone says how to stop.
    [Theory]
    [InlineData("3 pm works", null, false, "en", "Ana Sample: 3 pm works")]
    [InlineData("See you then!", null, true, "en", "Ana Sample: See you then! Reply STOP to opt out.")]
    [InlineData(
        "I applied",
        "Job",
        true,
        "en",
        "Ana Sample about \"Job\": I applied. Reply STOP to opt out."
    )]
    [InlineData("I applied", "Job", false, "en", "Ana Sample about \"Job\": I applied")]
    [InlineData("Oui", null, false, "fr", "Ana Sample: Oui")]
    [InlineData("Merci", null, true, "fr", "Ana Sample: Merci. ARRET pour ne plus recevoir de messages.")]
    [InlineData("Bonjour!", "Poste", false, "fr", "Ana Sample au sujet de \"Poste\": Bonjour!")]
    public void AMessageHoldsTheWordsOfTheUserAndLittleElse(
        string text,
        string? title,
        bool introduce,
        string language,
        string message
    ) => Assert.Equal(message, WordingRules.Message("Ana Sample", text, title, introduce, language));

    // Nobody needs a second word to learn when only one of them matters.
    [Fact]
    public void NoMessageAsksForHelpOrACode()
    {
        foreach (var language in new[] { WordingRules.English, WordingRules.French })
        {
            string[] messages =
            [
                Reminder(Visit, title: true, done: true, introduce: true),
                Invitation(Visit, "Hello", true, language, introduce: true),
                WordingRules.Message("Ana Sample", "Hello", "Visit", true, language),
                Notification("Could we do 4 pm?", false, true, introduce: true),
                WordingRules.Nothing(introduce: true),
            ];
            Assert.All(messages, text => Assert.DoesNotMatch(@"HELP|AIDE|\b[A-Z][0-9][A-Z][0-9]", text));
            Assert.All(messages, text => Assert.Matches(@"STOP|ARRET", text));
        }
    }

    // A person who gets a message of a user reads the name of that user, and never the product they do not know.
    [Fact]
    public void AMessageOfTheUserNeverNamesTheProduct()
    {
        const string Sender = "Ana Sample";
        foreach (var language in new[] { WordingRules.English, WordingRules.French })
        {
            string[] messages =
            [
                WordingRules.Invitation(Visit, Toronto, Sender, "Hello", true, true, language),
                WordingRules.Message(Sender, "Hello", null, true, language),
                WordingRules.Message(Sender, "Hello", "Visit", false, language),
                WordingRules.Goodbye(Sender, language),
                WordingRules.Help(Sender, language),
            ];
            Assert.All(messages, text => Assert.Contains(Sender, text));
            // The user can take their name away again, and an opt-out is still answered.
            string[] answers = [WordingRules.Goodbye("", language), WordingRules.Help("", language)];
            Assert.All([.. messages, .. answers], text =>
            {
                Assert.DoesNotContain("DayByDay", text, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(SegmentRules.Gsm, SegmentRules.Measure(text).Encoding);
            });
        }
        Assert.Equal(
            "Ana Sample: You are opted out and will receive no more messages.",
            WordingRules.Goodbye(Sender, WordingRules.English)
        );
        Assert.Equal(
            "This number sends messages from Ana Sample. Reply STOP to receive no more.",
            WordingRules.Help(Sender, WordingRules.English)
        );
        Assert.Equal(
            "This number sends personal messages. Reply STOP to receive no more.",
            WordingRules.Help("", WordingRules.English)
        );
    }

    [Theory]
    [InlineData("  Ana   Sample ", "Ana Sample")]
    [InlineData("Ana Maria de Souza", "Ana Maria de Souza")]
    [InlineData("J. O\u2019Neil", "J. O'Neil")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void ASenderIsAFirstAndALastName(string? name, string read) =>
        Assert.Equal(read, SenderRules.Read(name));

    [Theory]
    [InlineData("Ana")]
    [InlineData("DayByDay")]
    [InlineData("Ana 2")]
    [InlineData("Ana -")]
    [InlineData("Ana\nSample")]
    [InlineData("Ana Sample with a very long name that no phone could show in one single line of text")]
    public void ANameThatDoesNotSayWhoWritesIsRefused(string name)
    {
        var error = Assert.Throws<ApiErrorException>(() => SenderRules.Read(name));
        Assert.Equal(("invalid_message", 422), (error.Message, error.Status));
    }

    [Fact]
    public void SomebodyWithoutANameIsTheirLastDigits()
    {
        Assert.Equal("Sam Guest", WordingRules.Person("Sam Guest", "+15145550120"));
        Assert.Equal("the number ending in 0120", WordingRules.Person("", "+15145550120"));
        Assert.Equal("Sam Guest", ParticipantRules.Label("sms", "Sam Guest", "+15145550120", whole: false));
        Assert.EndsWith("0120", ParticipantRules.Label("sms", "", "+15145550120", whole: false));
        Assert.DoesNotContain("514", ParticipantRules.Label("sms", "", "+15145550120", whole: false));
        Assert.Equal("+1 514-555-0120", ParticipantRules.Label("sms", "", "+15145550120", whole: true));
        // An email address is what the user compares, so nothing of it is left out.
        Assert.Equal(
            "Sam Guest",
            ParticipantRules.Label("email", "Sam Guest", "sam@example.com", whole: false)
        );
        Assert.Equal("sam@example.com", ParticipantRules.Label("email", "", "sam@example.com", whole: false));
    }

    private static string Notification(
        string text,
        bool confirmed,
        bool preview,
        bool answers = true,
        bool introduce = false
    ) =>
        WordingRules.Notification(
            WordingRules.When(Visit, Toronto, WordingRules.English),
            "Sam Guest",
            text,
            confirmed,
            preview,
            answers,
            introduce
        );

    [Fact]
    public void TheOwnerLearnsThatSomeoneWroteAndReadsTheWordsOnlyWhenTheyChoseThat()
    {
        Assert.Equal(
            "DayByDay: a participant wrote about Tue, Dec 29, 3:30 pm. Reply with your answer, or open DayByDay.",
            Notification("Could we do 4 pm?", false, preview: false)
        );
        Assert.Equal(
            "DayByDay: Sam Guest wrote about Tue, Dec 29, 3:30 pm: \"Could we do 4 pm?\" Open DayByDay to answer.",
            Notification("Could we do 4 pm?", false, preview: true, answers: false)
        );
        Assert.Equal(
            "DayByDay: a participant confirmed Tue, Dec 29, 3:30 pm. Reply STOP to opt out.",
            Notification("CONFIRM", true, preview: false, introduce: true)
        );
        // A picture has no words, and an item can be without a date.
        Assert.Equal(
            "DayByDay: Sam Guest wrote. Open DayByDay to answer.",
            WordingRules.Notification("", "Sam Guest", "", false, true, false, false)
        );
    }

    // What the user's own phone reads after a text of theirs.
    [Fact]
    public void TheOwnerLearnsWhichOneTheirTextWasAboutOrThatItDidNothing()
    {
        Assert.Equal(
            "DayByDay: complete: Renew the passport - Wed, Dec 30.",
            WordingRules.Completed(Chore, Toronto, true)
        );
        Assert.Equal(
            "DayByDay: complete: a task for Wed, Dec 30.",
            WordingRules.Completed(Chore, Toronto, false)
        );
        Assert.Equal(
            "DayByDay: you get this reminder again Tue, Dec 29, 2:15 pm: an event on Tue, Dec 29, 3:30 pm.",
            WordingRules.Snoozed(Visit, Toronto, false, new(2026, 12, 29, 19, 15, 0, TimeSpan.Zero))
        );
        Assert.Equal(
            "DayByDay: your answer goes to Sam Guest about Tue, Dec 29, 3:30 pm.",
            WordingRules.Passed("Tue, Dec 29, 3:30 pm", "Sam Guest", true)
        );
        Assert.Equal(
            "DayByDay: your answer goes to a participant.",
            WordingRules.Passed("", "Sam Guest", false)
        );
        Assert.Equal(
            "DayByDay: your text changed nothing and went to nobody. Open DayByDay to see why.",
            WordingRules.Nothing(introduce: false)
        );
        Assert.EndsWith(" Reply STOP to opt out.", WordingRules.Nothing(introduce: true));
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
            Invitation(Visit, "", false, WordingRules.English, introduce: true),
            Invitation(Visit, "", false, WordingRules.French, introduce: true),
            WordingRules.Message("Ana", "Ok", "Ok", true, WordingRules.English),
            WordingRules.Message("Ana", "Ok", "Ok", true, WordingRules.French),
            WordingRules.Goodbye("Ana", WordingRules.English),
            WordingRules.Goodbye("Ana", WordingRules.French),
            WordingRules.Help("Ana", WordingRules.English),
            WordingRules.Help("Ana", WordingRules.French),
            WordingRules.OwnerGoodbye,
            WordingRules.OwnerHelp,
            Notification("Ok?", false, preview: true),
            WordingRules.Nothing(introduce: true),
            WordingRules.Completed(Visit, Toronto, true),
            WordingRules.Snoozed(Visit, Toronto, true, Visit.StartUtc!.Value),
            WordingRules.Passed("Tue, Dec 29, 3:30 pm", "Ana", true),
            .. Enumerable
                .Range(1, 12)
                .Select(month =>
                    WordingRules.When(Chore with { Date = new(2027, month, 1) }, Toronto, WordingRules.French)
                ),
        ];
        Assert.All(texts, text => Assert.Equal(SegmentRules.Gsm, SegmentRules.Measure(text).Encoding));
        Assert.All(texts, text => Assert.DoesNotContain("http", text));
        // An answer to an opt-out asks for nothing and fits in one segment.
        var longest = new string('n', SmsLimits.MaxSender);
        Assert.Equal(1, SegmentRules.Measure(WordingRules.Goodbye(longest, WordingRules.English)).Segments);
        Assert.Equal(1, SegmentRules.Measure(WordingRules.Goodbye(longest, WordingRules.French)).Segments);
        Assert.Equal(1, SegmentRules.Measure(WordingRules.OwnerGoodbye).Segments);
        Assert.Equal(1, SegmentRules.Measure(WordingRules.Nothing(introduce: true)).Segments);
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
