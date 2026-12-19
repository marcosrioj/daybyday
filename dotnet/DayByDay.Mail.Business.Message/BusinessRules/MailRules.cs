using System.Net.Mail;
using System.Text.RegularExpressions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Mail.Dtos.Mail;

namespace DayByDay.Mail.Business.Message.BusinessRules;

internal static partial class MailRules
{
    public const int MaxRecipients = 50;
    public const int MaxSubject = 250;
    public const int MaxBody = 16_000;

    [GeneratedRegex(@"\Aprojects/[a-z][a-z0-9-]{4,28}[a-z0-9]/topics/[A-Za-z][A-Za-z0-9._~%+-]{2,254}\z")]
    private static partial Regex Topic();

    [GeneratedRegex(
        @"\Aprojects/[a-z][a-z0-9-]{4,28}[a-z0-9]/subscriptions/[A-Za-z][A-Za-z0-9._~%+-]{2,254}\z"
    )]
    private static partial Regex Subscription();

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9.-]{0,99}@[a-z0-9][a-z0-9.-]{0,99}\.gserviceaccount\.com\z")]
    private static partial Regex ServiceAccount();

    public sealed record Message(string[] To, string[] Cc, string[] Bcc, string Subject, string Body);

    public static Message Validate(MailSendRequestDto request)
    {
        var to = Addresses(request.To);
        var cc = Addresses(request.Cc ?? []);
        var bcc = Addresses(request.Bcc ?? []);
        var subject = request.Subject?.Trim() ?? "";
        var all = to.Concat(cc).Concat(bcc).ToArray();
        if (
            to.Length == 0
            || all.Length > MaxRecipients
            || all.Distinct(StringComparer.OrdinalIgnoreCase).Count() != all.Length
            || subject.Length is 0 or > MaxSubject
            || subject.Any(char.IsControl)
            || request.Body is not { Length: <= MaxBody }
            || request.Body.Contains('\0')
        )
        {
            throw Invalid();
        }
        var task = request.ListId != null || request.TaskId != null;
        if (
            task && (string.IsNullOrEmpty(request.ListId) || string.IsNullOrEmpty(request.TaskId))
            || task && request.EventId != null
            || request.EventId is { Length: 0 }
        )
        {
            throw Invalid();
        }
        return new Message(to, cc, bcc, subject, request.Body);
    }

    // Accept bare addresses only so that header text can never carry additional fields.
    private static string[] Addresses(string[]? values)
    {
        if (values == null)
        {
            throw Invalid();
        }
        var result = new List<string>();
        foreach (var raw in values)
        {
            var value = raw?.Trim() ?? "";
            if (
                value.Length is 0 or > 254
                || value.Any(c => char.IsControl(c) || c is ',' or ';' or '<' or '>' or '"' or ' ')
                || !MailAddress.TryCreate(value, out var address)
                || address.Address != value
                || address.DisplayName.Length != 0
                || !address.Host.Contains('.')
            )
            {
                throw Invalid();
            }
            result.Add(value);
        }
        return result.ToArray();
    }

    public static void Validate(MailSettingsRequestDto request)
    {
        if (
            request.Topic != null && !Topic().IsMatch(request.Topic)
            || request.Subscription != null && !Subscription().IsMatch(request.Subscription)
            || request.ServiceAccount != null && !ServiceAccount().IsMatch(request.ServiceAccount)
            || request.TaskListId != null && !ValidListId(request.TaskListId)
            || request.TriageEnabled && request.TaskListId == null
            || !ValidZone(request.Zone)
        )
        {
            throw new ApiErrorException("invalid_mail_settings");
        }
    }

    public static bool ValidZone(string? zone) =>
        zone is { Length: > 0 and <= 100 }
        && TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var found)
        && (found.HasIanaId || zone == "UTC");

    // Use a concrete list ID so that each created task links to its own history.
    private static bool ValidListId(string id) =>
        id is { Length: > 0 and <= 512 }
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or ':' or '=');

    private static ApiErrorException Invalid() => new("invalid_mail");
}
