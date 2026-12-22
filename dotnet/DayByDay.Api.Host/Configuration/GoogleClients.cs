namespace DayByDay.Api.Host.Configuration;

// A Google OAuth Web client together with the one Gmail address allowed to own the installation.
public sealed record GoogleClient(string Owner, string Id, string Secret);

// The installation's Google OAuth clients and its owner, all from the host's environment. Nothing is written to disk
// and nothing is imported through the browser.
//
//   DAY_OWNER_EMAIL                    the Gmail address of the one owner
//   DAY_GOOGLE_CLIENT_ID / _SECRET     the Web client for sign-in, Tasks, Calendar and Gmail
//   DAY_GOOGLE_SCHEDULE_CLIENT_ID / _SECRET
//                                      an optional second Web client, used only to read task schedules
public sealed class GoogleClients(
    string? ownerEmail,
    string? clientId,
    string? clientSecret,
    string? scheduleId = null,
    string? scheduleSecret = null
)
{
    public static GoogleClients FromEnvironment() =>
        new(
            Read("DAY_OWNER_EMAIL"),
            Read("DAY_GOOGLE_CLIENT_ID"),
            Read("DAY_GOOGLE_CLIENT_SECRET"),
            Read("DAY_GOOGLE_SCHEDULE_CLIENT_ID"),
            Read("DAY_GOOGLE_SCHEDULE_CLIENT_SECRET")
        );

    // Null until the host supplies the owner and the client. Sign-in is then refused with google_setup_invalid.
    public GoogleClient? Standard { get; } = Build(ownerEmail, clientId, clientSecret);

    // Never falls back to the standard client, and is ignored when it is the same client.
    public GoogleClient? Schedule { get; } =
        Build(ownerEmail, scheduleId, scheduleSecret) is { } schedule && schedule.Id != clientId
            ? schedule
            : null;

    private static GoogleClient? Build(string? email, string? id, string? secret)
    {
        if (
            Owner(email) is not { } owner
            || id is not { Length: > 28 and <= 256 }
            || !id.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal)
            || id.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '.'))
            || secret is not { Length: > 0 and <= 512 }
            || secret.Any(c => c is < '!' or > '~')
        )
        {
            return null;
        }
        return new GoogleClient(owner, id, secret);
    }

    private static string? Owner(string? value)
    {
        const string suffix = "@gmail.com";
        var email = value?.Trim().ToLowerInvariant();
        return
            email is { } address
            && address.Length > suffix.Length
            && address.Length <= suffix.Length + 64
            && address.EndsWith(suffix, StringComparison.Ordinal)
            && address[..^suffix.Length].All(c => char.IsAsciiLetterOrDigit(c) || c == '.')
            ? address
            : null;
    }

    private static string? Read(string name) =>
        Environment.GetEnvironmentVariable(name) is { } value && value.Trim() is { Length: > 0 } text
            ? text
            : null;
}
