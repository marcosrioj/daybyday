namespace DayByDay.Planning.Business.TaskItem.Google;

internal static class GoogleLink
{
    // Keep first-party navigation separate from external links attached to a task.
    private static Uri? GoogleUri(string? value) =>
        Https(value) is { } uri
        && (uri.Host == "google.com" || uri.Host.EndsWith(".google.com", StringComparison.Ordinal))
            ? uri
            : null;

    public static string? ToGoogle(string? value) => GoogleUri(value)?.AbsoluteUri;

    public static string? ToTask(string? value)
    {
        // REST and schedules add different navigation parameters to the same task link.
        var uri = GoogleUri(value);
        if (
            uri is { Host: "tasks.google.com", Segments: [_, "task/", var id], Fragment: "", Query: not "" }
            && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            && uri.Query[1..]
                .Split('&')
                .All(parameter =>
                    parameter.StartsWith("sa=", StringComparison.Ordinal)
                    || parameter.StartsWith("authuser=", StringComparison.Ordinal)
                )
        )
        {
            return uri.GetLeftPart(UriPartial.Path);
        }
        return uri?.AbsoluteUri;
    }

    public static Uri? Https(string? value) =>
        value is { Length: > 0 and <= 4096 }
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort
        && uri.UserInfo.Length == 0
            ? uri
            : null;
}
