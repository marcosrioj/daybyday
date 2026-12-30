using DayByDay.Messages.Business.Conversation.Email.Abstractions;
using DayByDay.Planning.Business.TaskItem.Abstractions;
using DayByDay.Security.Business.Session.Integrations;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Common.Domain;

namespace DayByDay.Api.Host.Configuration;

// What planning and messages may use of the accounts that the user a request acts for has connected.
internal sealed class UserCredentials(ICurrentUser user, IIntegrationVault vault, ProviderTokens tokens)
    : IPlanningCredentials,
        IEmailCredentials
{
    string? IPlanningCredentials.Account(string provider) =>
        vault.Peek(user.UserId, provider) is { } grant
        && grant.Allows(Capabilities.Tasks)
        && grant.Allows(Capabilities.Calendar)
            ? grant.Subject
            : null;

    EmailAccount? IEmailCredentials.Account(string provider) =>
        vault.Peek(user.UserId, provider) is { } grant && grant.Allows(Capabilities.Mail)
            ? new(grant.Email, grant.Allows(Capabilities.MailManage))
            : null;

    public ValueTask<string?> GetAccessToken(string provider, CancellationToken ct) =>
        tokens.Get(user.UserId, provider, ct);
}
