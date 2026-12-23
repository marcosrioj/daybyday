using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Mail.Business.Message.Abstractions;
using DayByDay.Models.Mail.Dtos.Mail;
using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Security.Business.Session.Activity.Abstractions;

namespace DayByDay.Operations.Business.Backup.Settings;

// Read and write the settings that Mail and MCP access own through their feature interfaces. No read calls a provider.
// Credentials never pass through here.
internal sealed class BackupConfiguration(IMailService mail, IMcpAccessService assistants)
{
    public async Task<BackupSettings> Capture(CancellationToken ct)
    {
        var current = await mail.Status(ct);
        var rules = await assistants.Settings(ct);
        return new BackupSettings(
            new BackupMailSettings(current.TriageEnabled, current.TaskListId, current.Zone),
            new BackupAssistantSettings(rules.Rules, rules.AskDays)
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

    // Write only what differs, so that unchanged settings need no settings change at all. An archive that does not have
    // one of them leaves it alone.
    public async Task Apply(BackupSettings target, BackupSettings current, CancellationToken ct)
    {
        if (target.Mail != current.Mail)
        {
            await WriteMail(target.Mail, ct);
        }
        if (target.Assistants is { } rules && rules != current.Assistants)
        {
            await WriteAssistants(rules, ct);
        }
    }

    // A failure here must not mask the original error, and one that cannot be put back must not keep the other.
    public async Task<bool> TryRevert(BackupSettings previous, BackupSettings attempted)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var reverted = true;
        if (previous.Mail != attempted.Mail)
        {
            reverted &= await Try(() => WriteMail(previous.Mail, deadline.Token));
        }
        if (previous.Assistants is { } rules && attempted.Assistants != null && rules != attempted.Assistants)
        {
            reverted &= await Try(() => WriteAssistants(rules, deadline.Token));
        }
        return reverted;
    }

    private static async Task<bool> Try(Func<Task<bool>> write)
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
            new MailSettingsRequestDto(settings.TriageEnabled, settings.TaskListId, settings.Zone),
            ct
        );

    private Task<bool> WriteAssistants(BackupAssistantSettings settings, CancellationToken ct) =>
        assistants.SaveSettings(new McpSettingsDto(settings.Rules, settings.AskDays), ct);
}
