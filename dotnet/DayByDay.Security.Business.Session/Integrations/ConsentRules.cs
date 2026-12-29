using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Security.Business.Session.Integrations;

// What an attempt to sign in or to connect an account has to be. Nothing here says which part of it was wrong.
internal static class ConsentRules
{
    // The page to open after an account is connected.
    public const string Connected = "/?integration=connected";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    public static ApiErrorException Invalid => new("consent_invalid");

    // The origin comes from the approved host listener, never from an OAuth parameter.
    public static bool ValidOrigin(string origin) =>
        Uri.TryCreate(origin, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.UserInfo.Length == 0
        && origin == uri.GetLeftPart(UriPartial.Authority);

    public static bool ValidCode(string? code) => !string.IsNullOrWhiteSpace(code) && code.Length <= 4096;

    // The page to open after signing in: one of the app's own (pages in apps/web/src/shared/constants/app.ts), or Today.
    public static string SignInDestination(string? value)
    {
        if (value == null)
        {
            return "/#/today";
        }
        if (
            value.Length > 4096
            || !value.StartsWith("/#/", StringComparison.Ordinal)
            || value.Any(c => c is < '!' or > '~')
            || Uri.UnescapeDataString(value).Any(c => c == '\\' || char.IsControl(c))
            || value[3..].Split(['/', '?'], 2)[0]
                is not (
                    "today"
                    or "calendar"
                    or "questions"
                    or "messages"
                    or "activity"
                    or "admin"
                    or "settings"
                )
        )
        {
            throw new ApiErrorException("invalid_input", 400);
        }
        return value;
    }

    // The person is told why. Nothing else about the attempt is revealed.
    public static bool Explained(ApiErrorException error) =>
        error.Message
            is "signup_full"
                or "signup_limited"
                or "integration_in_use"
                or "encryption_unavailable";
}
