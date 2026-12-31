using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Messages.Business.Conversation.Abstractions;
using DayByDay.Models.Messages.Dtos.Settings;
using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Operations.Business.Backup.Archive;
using DayByDay.Security.Business.Session.Activity.Abstractions;

namespace DayByDay.Operations.Business.Backup.Settings;

// Read and write the settings that Messages and MCP access own through their feature interfaces. No read calls a provider.
// Credentials never pass through here.
internal sealed class BackupConfiguration(IMessageSettingsService messages, IMcpAccessService assistants)
{
    public async Task<BackupSettings> Capture(CancellationToken ct)
    {
        var choices = await messages.Choices(ct);
        var rules = await assistants.Settings(ct);
        return new BackupSettings(
            null,
            new BackupAssistantSettings(rules.Rules, rules.AskDays),
            [.. choices.Select(Of)]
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
        var chosen = BackupChoices.Target(target, current.Messages ?? []);
        if (chosen.Length > 0)
        {
            await WriteMessages(chosen, ct);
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
        var chosen = BackupChoices.Previous(previous.Messages ?? [], attempted);
        if (chosen.Length > 0)
        {
            reverted &= await Try(() => WriteMessages(chosen, deadline.Token));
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

    private Task<bool> WriteMessages(BackupMessageChoice[] choices, CancellationToken ct) =>
        messages.RestoreChoices([.. choices.Select(Of)], ct);

    private Task<bool> WriteAssistants(BackupAssistantSettings settings, CancellationToken ct) =>
        assistants.SaveSettings(new McpSettingsDto(settings.Rules, settings.AskDays), ct);

    private static BackupMessageChoice Of(MessageChoiceDto row) =>
        new(
            row.Channel,
            row.Provider,
            row.Address,
            row.Paused,
            row.Replies,
            row.Matching,
            row.Confirmations,
            row.Actions,
            row.Relay,
            row.Sorting,
            row.Creation,
            row.Linking,
            row.Suggestions,
            row.Notices,
            row.TaskListId,
            row.Zone,
            row.UnlinkedKeepDays
        );

    private static MessageChoiceDto Of(BackupMessageChoice row) =>
        new(
            row.Channel,
            row.Provider,
            row.Address,
            row.Paused,
            row.Replies,
            row.Matching,
            row.Confirmations,
            row.Actions,
            row.Relay,
            row.Sorting,
            row.Creation,
            row.Linking,
            row.Suggestions,
            row.Notices,
            row.TaskListId,
            row.Zone,
            row.UnlinkedKeepDays
        );
}
