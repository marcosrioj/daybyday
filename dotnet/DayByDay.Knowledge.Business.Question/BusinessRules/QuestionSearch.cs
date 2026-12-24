using DayByDay.Knowledge.Common.Persistence.Text;

namespace DayByDay.Knowledge.Business.Question.BusinessRules;

// Finds a term in the text of a question or its answer, in any case. The database holds that text encrypted, so it cannot
// compare it, and the search runs over the rows of one user after they are opened.
internal sealed class QuestionSearch(string term, bool ignoreAccents)
{
    private readonly string wanted = ignoreAccents ? Folded(term) : term;

    public bool Finds(string? text) =>
        text != null
        && (ignoreAccents ? Folded(text) : text).Contains(wanted, StringComparison.OrdinalIgnoreCase);

    private static string Folded(string text) => AccentFolding.Fold(AccentFolding.Composed(text));
}
