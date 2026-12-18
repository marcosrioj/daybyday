namespace DayByDay.Planning.Business.TaskItem.Google;

internal static class GoogleLink
{
    // Keep first-party navigation separate from external links attached to a task.
    public static string? ToGoogle(string? value) =>
        Https(value) is { } uri
        && (uri.Host == "google.com" || uri.Host.EndsWith(".google.com", StringComparison.Ordinal))
            ? uri.AbsoluteUri
            : null;

    public static Uri? Https(string? value) =>
        value is { Length: > 0 and <= 4096 }
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort
        && uri.UserInfo.Length == 0
            ? uri
            : null;
}
