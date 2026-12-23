using System.Security.Cryptography;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Integrations.Commands.BeginConsent;

// Signing in and connecting an account, for every provider. An attempt lives for five minutes, belongs to one browser
// and is used once.
internal sealed class BeginConsentCommandHandler(
    AccountProviders providers,
    ConsentAttempts attempts,
    ICurrentUser user,
    TimeProvider clock
) : IRequestHandler<BeginConsentCommand, string>
{
    public Task<string> Handle(BeginConsentCommand command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var provider = providers.Require(command.Provider, command.Purpose);
        if (!ConsentRules.ValidOrigin(command.Origin) || string.IsNullOrEmpty(command.Browser))
        {
            throw ConsentRules.Invalid;
        }
        var signIn = command.Purpose == ConsentPurpose.SignIn;
        var attempt = new ConsentAttempt(
            command.Purpose,
            command.Origin + SessionCookies.CallbackPath(provider.Id),
            RandomToken(),
            RandomToken(),
            RandomToken()
        );
        attempts.Open(
            new PendingConsent
            {
                Provider = provider,
                Attempt = attempt,
                Browser = command.Browser,
                Destination = signIn
                    ? ConsentRules.SignInDestination(command.ReturnTo)
                    : ConsentRules.Connected,
                ExpiresUtc = clock.GetUtcNow().Add(ConsentRules.Lifetime),
                UserId = signIn ? null : user.UserId,
            }
        );
        return Task.FromResult(provider.Authorize(attempt));
    }

    private static string RandomToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
}
