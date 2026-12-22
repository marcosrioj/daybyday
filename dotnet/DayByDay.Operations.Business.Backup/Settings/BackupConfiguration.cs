using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Operations.Business.Backup.Archive;

namespace DayByDay.Operations.Business.Backup.Settings;

// Read and write the settings that Mail owns through its feature interface. Neither read calls a provider.
// Credentials never pass through here.
internal sealed class BackupConfiguration(IMailService mail)
{
    public async Task<BackupSettings> Capture(CancellationToken ct)
    {
        var current = await mail.Status(ct);
        return new BackupSettings(
            new BackupMailSettings(
                current.Topic,
                current.Subscription,
                current.ServiceAccount,
                current.TriageEnabled,
                current.TaskListId,
                current.Zone
            )
        );
    }

    // A record-only safety copy can still be saved. Keep the reason a settings restore cannot proceed.
    public async Task<(BackupSettings? Settings, ApiErrorException? Error)> TryCapture(CancellationToken ct)
    {
        try
        {
            return (await Capture(ct), null);
        }
        catch (ApiErrorException error)
        {
            return (null, error);
        }
    }

    // Write only what differs, so that an unchanged installation needs no settings change at all.
    public async Task Apply(BackupSettings target, BackupSettings current, CancellationToken ct)
    {
        if (target.Mail != current.Mail)
        {
            await WriteMail(target.Mail, ct);
        }
    }

    // A failure here must not mask the original error.
    public async Task<bool> TryRevert(BackupSettings previous, BackupSettings attempted)
    {
        if (previous.Mail == attempted.Mail)
        {
            return true;
        }
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            return await WriteMail(previous.Mail, deadline.Token);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private Task<bool> WriteMail(BackupMailSettings settings, CancellationToken ct) =>
        mail.Configure(
            new MailSettingsRequestDto(
                settings.Topic,
                settings.Subscription,
                settings.ServiceAccount,
                settings.TriageEnabled,
                settings.TaskListId,
                settings.Zone
            ),
            ct
        );
}
