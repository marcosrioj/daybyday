using System.Net;
using System.Text.RegularExpressions;

namespace DayByDay.Planning.Business.TaskItem.BusinessRules;

// Finds the way into a video meeting in the text of an event or an email. Only the join pages of well-known meeting
// services count, so a map, a document or an unknown site never becomes the meeting link.
public static partial class MeetingLinks
{
    public const int MaxLength = 2048;

    [GeneratedRegex(
        """
        https://(?:
            meet\.google\.com/(?:lookup/|[a-z]{3}-)
          | (?:[a-z0-9-]+\.)*zoom(?:\.us|gov\.com)/(?:j|my|w|wc|s)/
          | teams\.(?:microsoft|live)\.com/(?:l/meetup-join|meet)/
          | (?:[a-z0-9-]+\.)*webex\.com/(?:meet/|join/|[\w.-]+/j\.php\?)
          | meet\.goto\.com/ | (?:[a-z0-9-]+\.)*gotomeeting\.com/join/
          | meet\.jit\.si/
        )[^\s<>"'()\[\]]*[\w/=-]
        """,
        RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace
    )]
    private static partial Regex JoinPages();

    // Google and mail filters can wrap an address in a redirect that carries the real one as a parameter.
    [GeneratedRegex("""[?&](?:q|url)=(https(?::|%3a)(?:/|%2f){2}[^\s<>"'&]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex Redirects();

    // The first one wins. The text may be HTML, where an address has its & written as &amp;.
    public static string? Find(params string?[] texts) =>
        texts
            .Select(text =>
                Redirects()
                    .Replace(WebUtility.HtmlDecode(text ?? ""), redirect =>
                        $" {Uri.UnescapeDataString(redirect.Groups[1].Value)} "
                    )
            )
            .SelectMany(text => JoinPages().Matches(text))
            .Select(match => Secure(match.Value))
            .FirstOrDefault(link => link != null);

    // An https address without a user name or password, or null.
    public static string? Secure(string? link) =>
        link is { Length: > 0 and <= MaxLength }
        && Uri.TryCreate(link.Trim(), UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.UserInfo.Length == 0
        && uri.AbsoluteUri.Length <= MaxLength
            ? uri.AbsoluteUri
            : null;
}
