using System.Globalization;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Activity.Commands.SaveMcpSettings;

// The person writes these in the browser. No MCP tool sends this command, so a text that an assistant reads can never
// change the rules that it follows.
internal sealed class SaveMcpSettingsCommandHandler(
    IUserDocuments documents,
    ICurrentUser user,
    IChangeLog log
) : IRequestHandler<SaveMcpSettingsCommand, bool>
{
    public async Task<bool> Handle(SaveMcpSettingsCommand command, CancellationToken ct)
    {
        var next = McpSettingsRules.Check(command.Settings);
        var before = McpSettingsDocument.Read(documents, user.UserId);
        ct.ThrowIfCancellationRequested();
        if (next == before)
        {
            return true;
        }
        documents.Write(user.UserId, McpSettingsDocument.Name, McpSettingsDocument.Text(next));
        await log.Record(
            "mcp_settings_update",
            "assistants",
            new FieldChange("Rules", before.Rules, next.Rules),
            new FieldChange("Ask again after a No", Interval(before.AskDays), Interval(next.AskDays))
        );
        return true;
    }

    private static string Interval(int days) =>
        days == 0 ? "Never" : string.Create(CultureInfo.InvariantCulture, $"{days} days");
}
