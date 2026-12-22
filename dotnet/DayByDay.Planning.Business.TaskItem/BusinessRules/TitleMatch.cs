namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// How much two titles say the same thing. Titles written by a model or by a provider name one subject with slightly
// different words, so equality alone misses a repeated record.
public static class TitleMatch
{
    // Titles this close name the same thing when something else, such as the date, also agrees.
    public const double Close = 0.6;

    // Folded words of three characters or more, and every number.
    public static HashSet<string> Words(string? title)
    {
        var folded = PlanningText.Fold(title);
        var text = new string(folded.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => word.Length > 2 || word.Any(char.IsDigit))
            .ToHashSet(StringComparer.Ordinal);
    }

    // The words both titles share, as a part of all their words. 0 when their numbers differ.
    public static double Score(string? one, string? other) =>
        Compare(one, other, (a, b, both) => a + b - both);

    // The words both titles share, as a part of the shorter title. For records that are already known to be related.
    public static double Overlap(string? one, string? other) =>
        Compare(one, other, (a, b, _) => Math.Min(a, b));

    private static double Compare(string? one, string? other, Func<int, int, int, int> whole)
    {
        var a = Words(one);
        var b = Words(other);
        if (a.Count == 0 || b.Count == 0)
        {
            // Titles without words to compare, such as a single short word, must be equal.
            var same = PlanningText.Fold(one).Trim() == PlanningText.Fold(other).Trim();
            return same && !string.IsNullOrWhiteSpace(one) ? 1 : 0;
        }
        // "Pay invoice 101" and "Pay invoice 102" are two records.
        if (!Numbers(a).SetEquals(Numbers(b)))
        {
            return 0;
        }
        var both = a.Count(b.Contains);
        return (double)both / whole(a.Count, b.Count, both);
    }

    private static HashSet<string> Numbers(HashSet<string> words) =>
        words.Where(word => word.Any(char.IsDigit)).ToHashSet(StringComparer.Ordinal);
}
