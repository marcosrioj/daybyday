using System.Globalization;
using System.Text;
using DayByDay.Common.EntityFramework.Core.Text;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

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

    // A LIKE pattern that matches the text literally. The escape character is !.
    public static string Pattern(string value) =>
        "%" + value.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
}
