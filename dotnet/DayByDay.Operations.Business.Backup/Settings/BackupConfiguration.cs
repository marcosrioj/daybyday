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
        var ai = await openAi.Status(ct);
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
                ai.ChatGpt.Model,
                ai.ChatGpt.Effort,
                ai.Platform.Model,
                ai.Platform.Effort
            )
        );
    }

    // A restore is the way back from damaged settings, so it must not depend on reading them.
    public async Task<BackupSettings?> TryCapture(CancellationToken ct)
    {
        try
        {
            return await Capture(ct);
        }
        catch (ApiErrorException)
        {
            return null;
        }
    }

    // Write only what differs, so that an unchanged installation needs no settings files at all. Without
    // the current settings, write both.
    public async Task Apply(BackupSettings target, BackupSettings? current, CancellationToken ct)
    {
        if (target.Mail != current?.Mail)
        {
            var settings = target.Mail;
            await mail.Configure(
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
        if (target.OpenAi != current?.OpenAi)
        {
            var settings = target.OpenAi;
            await openAi.RestoreChoice(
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
    }
}
