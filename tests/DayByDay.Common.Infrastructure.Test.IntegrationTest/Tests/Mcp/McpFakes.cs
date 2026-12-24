using System.Security.Cryptography;
using DayByDay.Api.Mcp;
using DayByDay.Models.Security.Dtos.Encryption;
using DayByDay.Models.Security.Dtos.McpAccess;
using DayByDay.Models.Security.Dtos.OAuth;
using DayByDay.Security.Business.Session.Activity.Abstractions;
using DayByDay.Security.Business.Session.Encryption.Abstractions;
using DayByDay.Security.Business.Session.OAuth;
using DayByDay.Security.Business.Session.OAuth.Abstractions;
using DayByDay.Security.Common.Domain;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Mcp;

// The access tokens of one synthetic user's assistant. The real authorization server has tests of its own.
internal sealed class FakeOAuth : IOAuthService
{
    private readonly Dictionary<string, OAuthPrincipalDto> tokens = [];

    public Guid User { get; } = Guid.NewGuid();
    public Guid Connection { get; } = Guid.NewGuid();

    // The user's answer about the central memory in the tokens issued from here on.
    public bool? Confirmed { get; set; }

    // The question that the next call returns, once.
    public string? Question { get; set; }
    public Exception? Failure { get; set; }

    // Whether an answer still counts for a question.
    public bool Accepts { get; set; } = true;
    public List<bool> Answers { get; } = [];
    public List<bool> Asked { get; } = [];

    // Replaces the assistant's token, so the one before stops working.
    public string Issue(params string[] scopes)
    {
        tokens.Clear();
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        tokens[token] = new(User, Connection, "fixture-client", "Muse", scopes, Confirmed);
        return token;
    }

    public void RevokeAll() => tokens.Clear();

    public Task<OAuthPrincipalDto?> Authenticate(string token, Guid address, CancellationToken ct) =>
        Task.FromResult(address == User ? tokens.GetValueOrDefault(token) : null);

    public Task<string> Metadata(Guid? address, CancellationToken ct) => throw new NotSupportedException();

    public Task<string> Register(OAuthRegistrationDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> Authorize(OAuthAuthorizeRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<OAuthRequestDto> Request(string id, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> Decide(string id, OAuthDecisionDto decision, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string> Token(OAuthTokenRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<bool> Revoke(string token, CancellationToken ct) => throw new NotSupportedException();

    public Task<OAuthConnectionPageDto> Connections(CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<bool> Disconnect(Guid id, CancellationToken ct) => throw new NotSupportedException();

    public Task<OAuthAuditPageDto> Audit(CancellationToken ct) => throw new NotSupportedException();

    public Task<bool> SetCentralMemory(Guid id, CentralMemoryRequestDto request, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<string?> AskCentralMemory(Guid id, bool form, CancellationToken ct)
    {
        Assert.Equal(Connection, id);
        Asked.Add(form);
        if (Failure != null)
        {
            throw Failure;
        }
        var asked = Question;
        Question = null;
        return Task.FromResult(asked);
    }

    public Task<bool> AnswerCentralMemory(Guid id, bool confirmed, CancellationToken ct)
    {
        Assert.Equal(Connection, id);
        Answers.Add(confirmed);
        return Task.FromResult(Accepts);
    }
}

// The user's rules and whether their assistant read the questions and answers, without a database.
internal sealed class FakeMcpAccess : IMcpAccessService
{
    public string Rules { get; set; } = "";
    public bool Read { get; set; }
    public int SettingsReads { get; private set; }

    public Task<McpAccessDto> Status(CancellationToken ct) => throw new NotSupportedException();

    public Task<McpSettingsDto> Settings(CancellationToken ct)
    {
        SettingsReads++;
        return Task.FromResult(new McpSettingsDto(Rules, 30));
    }

    public Task<bool> SaveSettings(McpSettingsDto settings, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<bool> HasReadMemory(CancellationToken ct) => Task.FromResult(Read);
}

// Whether the user has a key, without a database.
internal sealed class FakeEncryption : IEncryptionService
{
    public bool Encrypted { get; set; } = true;

    public Task<EncryptionDto> Status(CancellationToken ct) => Task.FromResult(new EncryptionDto(Encrypted));

    public Task<bool> ChangeKey(CancellationToken ct) => throw new NotSupportedException();
}

internal static class McpHost
{
    // The MCP endpoint as the host serves it at the address of this user.
    public static void MapMcpFor(this WebApplication app, Guid user)
    {
        app.Use(
            async (context, next) =>
            {
                context.Items[McpAddress.ItemKey] = user;
                await McpAccess.Validate(context.Request, context.RequestAborted);
                await next(context);
            }
        );
        app.MapMcp(McpAccess.Path);
    }
}
