namespace DayByDay.Knowledge.Common.Persistence.Configurations;

// The shadow properties that hold a question and its answer without accents. Read them with
// EF.Property<string>(row, QuestionSearch.Question) in a query. No code writes them.
public static class QuestionSearch
{
    public const string Question = "QuestionFolded";
    public const string Answer = "AnswerFolded";
}
