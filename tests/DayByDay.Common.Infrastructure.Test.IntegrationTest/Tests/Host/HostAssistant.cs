using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Business.Session.Users;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

// An assistant that a user approved for some permissions. It calls the tools over HTTP, through the address of the
// connector on the machine hostname.
internal sealed class HostAssistant(BrowserHost host, string machine, Guid user, string token)
{
    public static async Task<HostAssistant> Connect(
        BrowserHost host,
        string machine,
        Guid user,
        params string[] scopes
    )
    {
        const string redirect = "https://client.example.test/callback";
        const string verifier = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQ0123456789";
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var resource = $"https://{machine}{McpAddress.Path(user)}";
        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ActingUser>().Id = user;
        var service = scope.ServiceProvider.GetRequiredService<IOAuthService>();
        var registered = JsonDocument.Parse(
            await service.Register(new("Muse", [redirect], null, null, null), default)
        );
        var client = registered.RootElement.GetProperty("client_id").GetString()!;
        var location = await service.Authorize(
            new(client, redirect, "code", string.Join(' ', scopes), "s", challenge, "S256", resource),
            default
        );
        var approved = await service.Decide(
            location[(location.LastIndexOf('/') + 1)..],
            new(true, scopes, false),
            default
        );
        var code = QueryHelpers.ParseQuery(new Uri(approved).Query)["code"].ToString();
        var tokens = JsonDocument.Parse(
            await service.Token(
                new("authorization_code", code, redirect, client, verifier, null, null, null),
                default
            )
        );
        return new(host, machine, user, tokens.RootElement.GetProperty("access_token").GetString()!);
    }

    public async Task<HttpResponseMessage> Request(string tool, object arguments)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, McpAddress.Path(user))
        {
            Content = JsonContent.Create(
                new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    method = "tools/call",
                    @params = new { name = tool, arguments },
                }
            ),
        };
        request.Headers.Host = machine;
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("CF-Connecting-IP", "192.0.2.1");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        return await host.Send(request);
    }

    // The whole result of a call that reached the tool, also when it was refused there.
    private async Task<JsonElement> Result(string tool, object arguments)
    {
        using var response = await Request(tool, arguments);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, text);
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
        {
            text = text.Split('\n').First(row => row.StartsWith("data:", StringComparison.Ordinal))[5..];
        }
        return JsonDocument.Parse(text).RootElement.GetProperty("result").Clone();
    }

    private static bool Failed(JsonElement result) =>
        result.TryGetProperty("isError", out var failed) && failed.GetBoolean();

    // What a tool returned.
    public async Task<JsonElement> Call(string tool, object arguments)
    {
        var result = await Result(tool, arguments);
        Assert.False(Failed(result), result.GetRawText());
        return result.GetProperty("structuredContent");
    }

    // The details of a refusal with this stable code.
    public async Task<JsonElement> Refused(string code, string tool, object arguments)
    {
        var result = await Result(tool, arguments);
        Assert.True(Failed(result), result.GetRawText());
        var body = JsonDocument
            .Parse(result.GetProperty("content")[1].GetProperty("text").GetString()!)
            .RootElement;
        Assert.True(body.GetProperty("code").GetString() == code, body.GetRawText());
        return body.TryGetProperty("details", out var details) ? details : default;
    }

    // The permission that is missing for a tool.
    public async Task<string?> Missing(string tool, object arguments)
    {
        using var response = await Request(tool, arguments);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("details").GetProperty("requiredScope").GetString();
    }
}
