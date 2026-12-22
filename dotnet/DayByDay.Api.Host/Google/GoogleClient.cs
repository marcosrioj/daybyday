namespace DayByDay.Api.Host.Google;

// The host's Google OAuth Web client, from ENV_GOOGLE_CLIENT_ID and ENV_GOOGLE_CLIENT_SECRET. Every user signs in and
// connects a Google account through this one client.
public sealed record GoogleClient(string Id, string Secret)
{
    // Null until the host supplies both values. Signing in with Google is not offered then.
    public static GoogleClient? FromEnvironment() =>
        Parse(
            Environment.GetEnvironmentVariable("ENV_GOOGLE_CLIENT_ID"),
            Environment.GetEnvironmentVariable("ENV_GOOGLE_CLIENT_SECRET")
        );

    internal static GoogleClient? Parse(string? id, string? secret)
    {
        id = id?.Trim();
        secret = secret?.Trim();
        return
            id is { Length: > 28 and <= 256 }
            && id.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal)
            && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.')
            && secret is { Length: > 0 and <= 512 }
            && secret.All(c => c is >= '!' and <= '~')
            ? new GoogleClient(id, secret)
            : null;
    }

    // Never print the secret.
    public override string ToString() => $"GoogleClient {Id}";
}
