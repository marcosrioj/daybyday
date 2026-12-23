using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Dtos.McpAccess;

namespace DayByDay.Security.Business.Session.Activity;

// What a user may tell their assistants. The rules travel with the instructions of every assistant, so they are short and
// hold no credential.
public static class McpSettingsRules
{
    public const int MaxRules = 600;

    private static readonly int[] Intervals = [0, 7, 30, 90];

    // What holds for a user who never changed anything.
    public static readonly McpSettingsDto Default = new("", 30);

    public static McpSettingsDto Check(McpSettingsDto settings)
    {
        var rules = (settings.Rules ?? "").ReplaceLineEndings("\n").Trim();
        if (
            rules.Length > MaxRules
            || rules.Any(item => char.IsControl(item) && item != '\n')
            || ActivityDetail.ContainsCredential(rules)
        )
        {
            throw ApiErrorException.Rejected(
                "invalid_rules",
                "rules",
                $"Use up to {MaxRules} characters of plain text, without credentials."
            );
        }
        if (!Intervals.Contains(settings.AskDays))
        {
            throw ApiErrorException.Rejected("invalid_interval", "askDays", "Use 7, 30, 90, or 0 for never.");
        }
        return new(rules, settings.AskDays);
    }
}
