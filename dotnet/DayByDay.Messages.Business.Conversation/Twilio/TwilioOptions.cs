using System.Text.RegularExpressions;
using DayByDay.Messages.Business.Conversation.Sms;
using DayByDay.Messages.Business.Conversation.Sms.Provider;

namespace DayByDay.Messages.Business.Conversation.Twilio;

// The access to Twilio, from the environment of the host. An API key signs the requests and can be revoked by itself. The
// signing secret checks what Twilio sends: the auth token of the account, or the shared key it signs with. Nothing here
// reaches the database, a log or a page.
internal sealed partial class TwilioOptions(
    string? accountSid,
    string? apiKey,
    string? apiSecret,
    string? signingSecret,
    string? hostname
) : ISmsSetup
{
    public string? AccountSid { get; } = Match(Account(), accountSid);
    public string? ApiKey { get; } = Match(Key(), apiKey);
    public string? ApiSecret { get; } = Secret(apiSecret);
    public string? SigningSecret { get; } = Secret(signingSecret);

    public bool HasCredentials => AccountSid != null && ApiKey != null && ApiSecret != null;
    public bool HasSigningSecret => SigningSecret != null;

    // The addresses that Twilio calls. They come from the public hostname of the installation and never from a request,
    // because the signature covers them.
    public string? InboundUrl => Address(SmsWebhook.InboundPath);

    public string? StatusUrl(string reference) => Address(SmsWebhook.StatusPrefix + reference);

    public static TwilioOptions FromEnvironment() =>
        new(
            Environment.GetEnvironmentVariable("ENV_TWILIO_ACCOUNT_SID"),
            Environment.GetEnvironmentVariable("ENV_TWILIO_API_KEY"),
            Environment.GetEnvironmentVariable("ENV_TWILIO_API_SECRET"),
            Environment.GetEnvironmentVariable("ENV_TWILIO_SIGNING_SECRET"),
            Environment.GetEnvironmentVariable("ENV_MCP_HOSTNAME")
        );

    private string? Address(string path) =>
        string.IsNullOrWhiteSpace(hostname) ? null : $"https://{hostname.Trim()}{path}";

    private static string? Match(Regex form, string? value) =>
        value?.Trim() is { } text && form.IsMatch(text) ? text : null;

    private static string? Secret(string? value) => value?.Trim() is { Length: >= 16 } text ? text : null;

    [GeneratedRegex(@"\AAC[0-9a-f]{32}\z")]
    private static partial Regex Account();

    [GeneratedRegex(@"\ASK[0-9a-f]{32}\z")]
    private static partial Regex Key();
}
