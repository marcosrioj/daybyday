using System.Text;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Knowledge.Business.Question.BusinessRules;

internal static class QuestionRules
{
    public static string Question(string? value)
    {
        var text = value?.Trim();
        if (text is not { Length: > 0 and <= 500 } || text.Contains('\0'))
        {
            throw new ApiErrorException("invalid_question");
        }
        return text;
    }

    public static string? Answer(string? value)
    {
        var text = value?.Trim();
        if (text is { Length: > 8000 } || text?.Contains('\0') == true)
        {
            throw new ApiErrorException("invalid_answer");
        }
        return string.IsNullOrEmpty(text) ? null : text;
    }

    public static string[] Tags(string[]? values)
    {
        if (values is null or { Length: > 12 })
        {
            throw new ApiErrorException("invalid_tags");
        }

        // Deduplicate before storage so counting tags counts distinct questions.
        return values.Select(value => Tag(value, "invalid_tags")).Distinct(StringComparer.Ordinal).ToArray();
    }

    public static string Tag(string? value, string error)
    {
        var tag = value?.Trim().Normalize().ToLowerInvariant();
        if (tag is not { Length: > 0 and <= 48 })
        {
            throw new ApiErrorException(error);
        }
        foreach (var rune in tag.EnumerateRunes())
        {
            if (!Rune.IsLetterOrDigit(rune) && rune.Value is not (' ' or '.' or '-' or '_'))
            {
                throw new ApiErrorException(error);
            }
        }
        return tag;
    }

    public static string? Search(string? value, int maximumLength, int offset, int limit)
    {
        var text = value?.Trim();
        if (
            offset < 0
            || limit is < 1 or > 100
            || text?.Length > maximumLength
            || text?.Contains('\0') == true
        )
        {
            throw new ApiErrorException("invalid_question_filter");
        }
        return string.IsNullOrEmpty(text) ? null : text;
    }

    public const string SortUpdated = "updated";
    public const string SortName = "name";
    public const string SortUnanswered = "unanswered";
    public const string SortCount = "count";

    // An omitted order keeps each list's default: newest update for questions and name for tags.
    public static string? QuestionSort(string? value) =>
        value is null or SortUpdated or SortName or SortUnanswered
            ? value
            : throw new ApiErrorException("invalid_question_filter");

    public static string? TagSort(string? value) =>
        value is null or SortName or SortCount
            ? value
            : throw new ApiErrorException("invalid_question_filter");

    // The range is half open: updatedFrom is included and updatedBefore is not.
    public static void UpdatedRange(DateTimeOffset? from, DateTimeOffset? before)
    {
        if (from >= before)
        {
            throw new ApiErrorException("invalid_question_filter");
        }
    }

    public static string Source(string value) =>
        value is "web" or "api" or "mcp" ? value : throw new ApiErrorException("invalid_question");

    public static void CheckVersion(int expected, int actual)
    {
        if (expected < 1 || expected != actual)
        {
            throw ApiErrorException.Conflict;
        }
    }
}
