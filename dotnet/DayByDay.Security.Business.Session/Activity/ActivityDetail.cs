using System.Text.RegularExpressions;

namespace DayByDay.Security.Business.Session.Activity;

public static partial class ActivityDetail
{
    // What the caller of a rejected detail is told.
    public const string Rule =
        "Use 1 to 2000 characters that say what was asked and what changes, without credentials.";

    // Reject common pasted credentials across both entry points. Detail remains untrusted user text.
    [GeneratedRegex(
        @"(?i)\bbearer\s+|\b[0-9a-f]{64}\b|\b(?:ya29\.|GOCSPX-|AIza[\w-]{20,}|sk-(?:proj|svcacct)-|gh[pousr]_|github_pat_)|\b1//[a-z0-9_-]{20,}|-----BEGIN [A-Z ]*PRIVATE KEY-----|\b(refresh_token|access_token|client_secret|api[_-]?key|password)\b[""']?\s*[:=]"
    )]
    private static partial Regex Credential();

    internal static bool ContainsCredential(string value) => Credential().IsMatch(value);

    public static bool Valid(string? detail) =>
        detail is { Length: > 0 and <= 2000 }
        && !string.IsNullOrWhiteSpace(detail)
        && !detail.Contains('\0')
        && !ContainsCredential(detail);
}
