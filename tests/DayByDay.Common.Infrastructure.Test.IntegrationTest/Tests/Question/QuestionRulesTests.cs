using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Knowledge.Business.Question.BusinessRules;
using DayByDay.Knowledge.Common.Persistence.Text;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Question;

public sealed class QuestionRulesTests
{
    [Fact]
    public void UnansweredIsStoredAsNullAndAnsweredTextKeepsItsFormatting()
    {
        Assert.Equal("When?", QuestionRules.Question("  When?\n"));
        Assert.Null(QuestionRules.Answer(null));
        Assert.Null(QuestionRules.Answer("\r\n "));
        Assert.Equal("First\n  Next", QuestionRules.Answer(" First\n  Next\n"));
        Assert.Equal(500, QuestionRules.Question(new string('Q', 500)).Length);
        Assert.Equal(8000, QuestionRules.Answer(new string('A', 8000))!.Length);
    }

    [Fact]
    public void InvalidEntriesReportTheCorrectField()
    {
        Reject("invalid_question", () => QuestionRules.Question(null));
        Reject("invalid_question", () => QuestionRules.Question("\n"));
        Reject("invalid_question", () => QuestionRules.Question("bad\0value"));
        Reject("invalid_question", () => QuestionRules.Question(new string('Q', 501)));
        Reject("invalid_answer", () => QuestionRules.Answer("bad\0value"));
        Reject("invalid_answer", () => QuestionRules.Answer(new string('A', 8001)));
        Reject("invalid_question", () => QuestionRules.Source("unknown"));
    }

    [Fact]
    public void CanonicalTagsAreDistinctAndKeepTheirFirstAppearanceOrder()
    {
        Assert.Empty(QuestionRules.Tags([]));
        Assert.Equal(
            new[] { "café", "focus time", "work.2-main_category" },
            QuestionRules.Tags([" CAFÉ ", "Focus Time", "Cafe\u0301", "work.2-main_category", "FOCUS TIME"])
        );
        Assert.Equal(48, Assert.Single(QuestionRules.Tags([new string('a', 48)])).Length);
        Assert.Equal(12, QuestionRules.Tags(Enumerable.Range(1, 12).Select(i => $"tag{i}").ToArray()).Length);
        Reject("invalid_tags", () => QuestionRules.Tags(Enumerable.Repeat("repeated", 13).ToArray()));
        Reject("invalid_tags", () => QuestionRules.Tags([new string('a', 49)]));
        Reject("invalid_tags", () => QuestionRules.Tags(null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("project,work")]
    [InlineData("project\nwork")]
    [InlineData("project\0work")]
    [InlineData("<work>")]
    public void ARejectedTagCannotSilentlyRemoveOtherTags(string? value) =>
        Reject("invalid_tags", () => QuestionRules.Tags(["valid", value!]));

    [Theory]
    [InlineData(1, 2)]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    public void StaleOrMissingVersionsRequireARefresh(int expected, int actual)
    {
        var error = Assert.Throws<ApiErrorException>(() => QuestionRules.CheckVersion(expected, actual));
        Assert.Equal(409, error.Status);
        Assert.Equal("revision_conflict", error.Message);
    }

    [Theory]
    [InlineData("100%_!", false, "Pay 100%_! now", true)]
    [InlineData("100%_!", false, "Pay 100 now", false)]
    [InlineData(@"back\slash", false, @"A BACK\SLASH here", true)]
    [InlineData("résumé", false, "The RÉSUMÉ from May", true)]
    [InlineData("resume", false, "The résumé from May", false)]
    [InlineData("resume", true, "The RÉSUMÉ from May", true)]
    [InlineData("RÉSUMÉ", true, "The resume from May", true)]
    [InlineData("cafe\u0301", true, "The best cafe", true)]
    [InlineData("anything", true, null, false)]
    public void ASearchFindsTheTermAsItIsInAnyCase(string term, bool accents, string? text, bool found) =>
        Assert.Equal(found, new QuestionSearch(term, accents).Finds(text));

    [Theory]
    [InlineData("Which café has the résumé?", " WHICH  CAFE\thas the\nRE\u0301SUME\u0301? ", true)]
    [InlineData("ΠΟΥ ΕΙΝΑΙ ΤΟ ΚΛΕΙΔΙ ΤΗΣ;", "που ειναι το κλειδι της;", true)]
    [InlineData("Where is it?", "Where is it", false)]
    [InlineData("Is it now?", "Is now it?", false)]
    public void TheSameWordsAreTheSameQuestionHoweverTheyWereTyped(string one, string other, bool same) =>
        Assert.Equal(same, AccentFolding.Plain(one) == AccentFolding.Plain(other));

    private static void Reject(string code, Action action)
    {
        var error = Assert.Throws<ApiErrorException>(action);
        Assert.Equal(422, error.Status);
        Assert.Equal(code, error.Message);
    }
}
