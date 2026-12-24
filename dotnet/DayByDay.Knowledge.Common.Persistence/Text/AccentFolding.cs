using System.Text;
using DayByDay.Common.EntityFramework.Core.Text;

namespace DayByDay.Knowledge.Common.Persistence.Text;

// Text without accents, with the same letters that the search of tasks folds in the database. Questions are encrypted
// there, so both sides of a comparison are folded here.
public static class AccentFolding
{
    private static readonly char[] Letters = Table();

    public static string Fold(string value) => string.Create(value.Length, value, static (folded, text) =>
        {
            for (var index = 0; index < folded.Length; index++)
            {
                var letter = text[index];
                folded[index] = letter < Letters.Length ? Letters[letter] : letter;
            }
        });

    // The one form of every text that reads the same however it was typed: the same words in the same order, without case,
    // accents or repeated spaces.
    public static string Plain(string value) =>
        string.Join(' ', Fold(Composed(value)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToUpperInvariant();

    // A letter and a mark that were typed apart become the one letter that the table knows.
    public static string Composed(string value) => value.Normalize(NormalizationForm.FormC);

    private static char[] Table()
    {
        var letters = new char[AccentFold.From.Max() + 1];
        for (var letter = 0; letter < letters.Length; letter++)
        {
            letters[letter] = (char)letter;
        }
        for (var index = 0; index < AccentFold.From.Length; index++)
        {
            letters[AccentFold.From[index]] = AccentFold.To[index];
        }
        return letters;
    }
}
