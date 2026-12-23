using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Security.Business.Session.Activity;

// One user's rules for their assistants and how long after a no they are asked again about the central memory, kept as a
// private document of theirs.
internal static class McpSettingsDocument
{
    public const string Name = "assistants";

    public static McpSettingsDto Read(IUserDocuments documents, Guid userId)
    {
        if (documents.Read(userId, Name) is not { } text)
        {
            return McpSettingsRules.Default;
        }
        try
        {
            return JsonSerializer.Deserialize<McpSettingsDto>(text, JsonSerializerOptions.Web)
                ?? McpSettingsRules.Default;
        }
        catch (JsonException)
        {
            throw new ApiErrorException("storage_unavailable", 503);
        }
    }

    public static string Text(McpSettingsDto settings) =>
        JsonSerializer.Serialize(settings, JsonSerializerOptions.Web);
}
