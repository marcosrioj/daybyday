using System.Text.RegularExpressions;

namespace DayByDay.Security.Business.Session.Activity;

public static partial class ActivityDetail
{
    // Reject common pasted credentials across both entry points. Detail remains untrusted user text.
    [GeneratedRegex(
        @"(?i)\bbearer\s+|\b[0-9a-f]{64}\b|\bya29\.|\b1//[a-z0-9_-]{20,}|-----BEGIN [A-Z ]*PRIVATE KEY-----|\b(refresh_token|access_token|client_secret|password)\b[""']?\s*[:=]"
    )]
    private static partial Regex Credential();

    public static bool Valid(string? detail) =>
        detail is { Length: > 0 and <= 2000 }
        && !string.IsNullOrWhiteSpace(detail)
        && !detail.Contains('\0')
        && !Credential().IsMatch(detail);
}
