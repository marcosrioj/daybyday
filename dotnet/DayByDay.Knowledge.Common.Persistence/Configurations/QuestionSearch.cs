namespace DayByDay.Knowledge.Common.Persistence.Configurations;

// The shadow properties that hold a question and its answer without accents. Read them with
// EF.Property<string>(row, QuestionSearch.Question) in a query. No code writes them.
public static class QuestionSearch
{
    public const string Question = "QuestionFolded";
    public const string Answer = "AnswerFolded";

    // Unicode case matching, even on a database initialized with the C locale.
    public const string Collation = "pg_unicode_fast";

    // A mark that was typed apart from its letter. The folded copies keep it, because they replace whole letters only.
    public const string LooseMark = "[\u0300-\u036F]";

    // An ILIKE pattern for a text that contains this one. "!" is the escape character.
    public static string Containing(string text) => $"%{Literal(text)}%";

    // An ILIKE pattern for a text that has these words in this order, with anything between them.
    public static string InOrder(IEnumerable<string> words) => string.Join('%', words.Select(Literal));

    private static string Literal(string text) =>
        text.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");
}
