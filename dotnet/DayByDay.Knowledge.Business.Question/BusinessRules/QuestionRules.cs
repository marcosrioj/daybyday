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
            throw ApiErrorException.Rejected("invalid_question", "question", "Use 1 to 500 characters.");
        }
        return text;
    }

    public static string? Answer(string? value)
    {
        var text = value?.Trim();
        if (text is { Length: > 8000 } || text?.Contains('\0') == true)
        {
            throw ApiErrorException.Rejected("invalid_answer", "answer", "Use at most 8000 characters.");
        }
        return string.IsNullOrEmpty(text) ? null : text;
    }

    public static string[] Tags(string[]? values)
    {
        if (values is null or { Length: > 12 })
        {
            throw ApiErrorException.Rejected("invalid_tags", "tags", "Send a list of at most 12 tags.");
        }

        // Deduplicate before storage so counting tags counts distinct questions.
        return values
            .Select(value => Tag(value, "invalid_tags", "tags"))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    public static string Tag(string? value, string error, string field = "tag")
    {
        var tag = value?.Trim().Normalize().ToLowerInvariant();
        if (
            tag is not { Length: > 0 and <= 48 }
            || tag.EnumerateRunes()
                .Any(rune => !Rune.IsLetterOrDigit(rune) && rune.Value is not (' ' or '.' or '-' or '_'))
        )
        {
            throw ApiErrorException.Rejected(
                error,
                field,
                "A tag holds 1 to 48 letters, digits, spaces, dots, hyphens or underscores."
            );
        }
        return tag;
    }

    private static ApiErrorException InvalidFilter(string field, string reason) =>
        ApiErrorException.Rejected("invalid_question_filter", field, reason);

    public static string? Search(string? value, int maximumLength, int offset, int limit)
    {
        var text = value?.Trim();
        if (offset < 0)
        {
            throw InvalidFilter("offset", "Use 0 or more.");
        }
        if (limit is < 1 or > 100)
        {
            throw InvalidFilter("limit", "Use 1 to 100.");
        }
        if (text?.Length > maximumLength || text?.Contains('\0') == true)
        {
            throw InvalidFilter("search", $"Use at most {maximumLength} characters.");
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
            : throw InvalidFilter("sort", $"Use {SortUpdated}, {SortName} or {SortUnanswered}.");

    public static string? TagSort(string? value) =>
        value is null or SortName or SortCount
            ? value
            : throw InvalidFilter("sort", $"Use {SortName} or {SortCount}.");

    // The range is half open: updatedFrom is included and updatedBefore is not.
    public static void UpdatedRange(DateTimeOffset? from, DateTimeOffset? before)
    {
        if (from >= before)
        {
            throw InvalidFilter("updatedFrom", "Use an instant before updatedBefore.");
        }
    }

    public static string Source(string value) =>
        value is "web" or "mcp" ? value : throw new ApiErrorException("invalid_question");

    // An item of a batch without what its action needs.
    public static ApiErrorException Incomplete() =>
        ApiErrorException.Rejected(
            "invalid_question",
            "items",
            "An item is incomplete. Send every field that the tool names."
        );

    public static void CheckVersion(int expected, int actual)
    {
        if (expected < 1 || expected != actual)
        {
            throw ApiErrorException.Conflict;
        }
    }
}
