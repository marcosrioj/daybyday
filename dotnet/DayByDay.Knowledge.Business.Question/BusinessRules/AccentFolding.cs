using System.Globalization;
using System.Text;
using DayByDay.Common.EntityFramework.Core.Text;

namespace DayByDay.Knowledge.Business.Question.BusinessRules;

// Latin letters with marks and the plain letter each one folds to. PostgreSQL's translate() applies
// the same table to stored text, and Fold applies it to the search term, so both sides agree. The table itself
// lives in AccentFold, which the generated search columns of the migrations also use.
internal static class AccentFolding
{
    public const string From = AccentFold.From;

    public const string To = AccentFold.To;

    public static string Fold(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value.Normalize(NormalizationForm.FormC))
        {
            var at = From.IndexOf(c, StringComparison.Ordinal);
            builder.Append(at >= 0 ? To[at] : c);
        }
        return builder.ToString();
    }

    // The words of a text without accents.
    public static string[] Words(string value) =>
        Fold(value).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    // Whether two texts are the same however they were typed: the same words in the same order, without case or accents.
    public static bool Same(string[] one, string[] other) =>
        one.SequenceEqual(other, StringComparer.OrdinalIgnoreCase);
}
