namespace DayByDay.Models.Security.Constants;

public static class SessionCookies
{
    public const string Session = "__Host-DayByDay";
    public const string Anti = "__Host-Anti";
    public const string Consent = "__Host-Consent";

    // Where a provider sends the browser back. The address is registered with the provider's client.
    public static string CallbackPath(string provider) => $"/api/session/{provider}/callback";
}
