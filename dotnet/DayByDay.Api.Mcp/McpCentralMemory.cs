using System.Text.Json;
using DayByDay.Models.Planning.Dtos.Overview;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace DayByDay.Api.Mcp;

// Prepares what today_context tells the assistant about itself, and puts the question about the central memory to the user
// when it is due. It runs before the call is logged, because a call that comes back with a form has not run yet.
internal static class McpCentralMemory
{
    public const string Tool = "today_context";

    // The name of the form in the answer of this server and in the call that brings its result back.
    public const string Form = "central_memory";
    public const string Field = "answer";
    public const string Yes = "yes";
    public const string No = "no";

    public static async Task<TodayAssistantDto> Prepare(
        HttpContext http,
        McpServer server,
        RequestParams call,
        CancellationToken ct
    )
    {
        var principal = McpPrincipal.Current(http);
        var oauth = http.RequestServices.GetRequiredService<IOAuthService>();
        var confirmed = principal.CentralMemory;
        if (Answer(call) is { } answer && await oauth.AnswerCentralMemory(principal.ConnectionId, answer, ct))
        {
            confirmed = answer;
        }
        // A server may send a form only to a client that names the ability in this very call, which clients of the earlier
        // handshake cannot do here.
        var form = server.IsMrtrSupported && server.ClientCapabilities?.Elicitation?.Form != null;
        var question = await oauth.AskCentralMemory(principal.ConnectionId, form, ct);
        if (form && question != null)
        {
            throw new InputRequiredException(
                new Dictionary<string, InputRequest>
                {
                    [Form] = InputRequest.ForElicitation(Elicitation(question)),
                }
            );
        }
        var settings = await http.RequestServices.GetRequiredService<IMcpAccessService>().Settings(ct);
        var encryption = await http.RequestServices.GetRequiredService<IEncryptionService>().Status(ct);
        return new(
            confirmed,
            settings.Rules.Length == 0 ? null : settings.Rules,
            question,
            McpInstructions.Encryption(encryption.Encrypted)
        );
    }

    // One choice without a default, so nothing is confirmed by accepting the form as it opened.
    private static ElicitRequestParams Elicitation(string question) =>
        new()
        {
            Message = question,
            RequestedSchema = new()
            {
                Properties = new Dictionary<string, ElicitRequestParams.PrimitiveSchemaDefinition>
                {
                    [Field] = new ElicitRequestParams.TitledSingleSelectEnumSchema
                    {
                        Title = "Central memory",
                        OneOf =
                        [
                            new() { Const = Yes, Title = "Yes, use my questions and answers" },
                            new() { Const = No, Title = "No, only when I ask" },
                        ],
                    },
                },
                Required = [Field],
            },
        };

    // Null for a form that was declined, closed or filled in with something else. A client can send the first two without
    // showing anything, so they are no answer.
    private static bool? Answer(RequestParams call)
    {
        if (call.InputResponses?.TryGetValue(Form, out var response) != true)
        {
            return null;
        }
        try
        {
            return
                response!.Deserialize(InputResponse.ElicitResultJsonTypeInfo) is { IsAccepted: true } result
                && result.Content?.TryGetValue(Field, out var value) == true
                && value.ValueKind == JsonValueKind.String
                ? value.GetString() switch
                {
                    Yes => true,
                    No => false,
                    _ => null,
                }
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
