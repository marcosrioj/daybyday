using DayByDay.Assistant.Business.OpenAi.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Assistant.Dtos.OpenAi;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Operations.Business.Backup.Archive;

namespace DayByDay.Operations.Business.Backup.Settings;

// Read and write the settings that Mail and Assistant own through their feature interfaces. Neither read
// calls a provider. Credentials never pass through here.
internal sealed class BackupConfiguration(IMailService mail, IOpenAiService openAi)
{
    public async Task<BackupSettings> Capture(CancellationToken ct)
    {
        var current = await mail.Status(ct);
        var ai = await openAi.CaptureChoice(ct);
        return new BackupSettings(
            new BackupMailSettings(
                current.Topic,
                current.Subscription,
                current.ServiceAccount,
                current.TriageEnabled,
                current.TaskListId,
                current.Zone
            ),
            new BackupOpenAiSettings(
                ai.Provider,
                ai.ChatGptModel,
                ai.ChatGptEffort,
                ai.PlatformModel,
                ai.PlatformEffort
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

    // Write only what differs, so that an unchanged installation needs no settings files at all.
    public async Task Apply(BackupSettings target, BackupSettings current, CancellationToken ct)
    {
        if (target.Mail != current.Mail)
        {
            await WriteMail(target.Mail, ct);
        }
        if (target.OpenAi != current.OpenAi)
        {
            await WriteOpenAi(target.OpenAi, ct);
        }
    }

    // A failure in one feature must not prevent recovery of the other or mask the original error.
    public async Task<bool> TryRevert(BackupSettings previous, BackupSettings attempted)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mailRestored =
            previous.Mail == attempted.Mail || await TryWrite(() => WriteMail(previous.Mail, deadline.Token));
        var aiRestored =
            previous.OpenAi == attempted.OpenAi
            || await TryWrite(() => WriteOpenAi(previous.OpenAi, deadline.Token));
        return mailRestored && aiRestored;
    }

    private static async Task<bool> TryWrite(Func<Task<bool>> write)
    {
        try
        {
            return await write();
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

    private Task<bool> WriteOpenAi(BackupOpenAiSettings settings, CancellationToken ct) =>
        openAi.RestoreChoice(
            new OpenAiChoiceDto(
                settings.Provider,
                settings.ChatGptModel,
                settings.ChatGptEffort,
                settings.PlatformModel,
                settings.PlatformEffort
            ),
            ct
        );
}
