using DayByDay.Models.Messages.Constants;

namespace DayByDay.Messages.Business.Conversation.Sms;

// Where the provider reports messages and statuses, through the private connector only. The status address ends with the
// random reference of one attempt: 32 lower-case hexadecimal characters that say nothing about anyone.
public static class SmsWebhook
{
    public const string InboundPath = "/api/sms/inbound";
    public const string StatusPrefix = "/api/sms/status/";
    public const int MaxBytes = SmsLimits.MaxCallbackBytes;
    public const int ReferenceLength = 32;

    // Whether a path is one of the two, spelled exactly.
    public static bool Matches(string? path) =>
        path == InboundPath
        || (
            path?.StartsWith(StatusPrefix, StringComparison.Ordinal) == true
            && IsReference(path[StatusPrefix.Length..])
        );

    // Whether a path is one of the two or a variant of it, such as another case or something after it. A host that keeps
    // these paths to the connector refuses all of them everywhere else.
    public static bool IsNear(string? path) =>
        path != null && (Within(path, InboundPath) || Within(path, StatusPrefix.TrimEnd('/')));

    private static bool Within(string path, string area) =>
        path.StartsWith(area, StringComparison.OrdinalIgnoreCase)
        && (path.Length == area.Length || path[area.Length] == '/');

    public static bool IsReference(string? value) =>
        value is { Length: ReferenceLength } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
