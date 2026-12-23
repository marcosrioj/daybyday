using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Security.Constants;
using DayByDay.Security.Business.Session.Integrations.Abstractions;
using DayByDay.Security.Business.Session.Users.Commands.SignInUser;
using MediatR;

namespace DayByDay.Security.Business.Session.Integrations.Commands.CompleteConsent;

internal sealed class CompleteConsentCommandHandler(
    ConsentAttempts attempts,
    IIntegrationVault vault,
    ISender sender
) : IRequestHandler<CompleteConsentCommand, ConsentResult>
{
    public async Task<ConsentResult> Handle(CompleteConsentCommand command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Consume only this browser's attempt, before contacting the provider.
        var pending = attempts.Take(command.State, item => Mine(item, command)) ?? throw ConsentRules.Invalid;
        try
        {
            if (!ConsentRules.ValidCode(command.Code))
            {
                throw ConsentRules.Invalid;
            }
            var account = await pending.Provider.Exchange(pending.Attempt, command.Code, ct);
            ct.ThrowIfCancellationRequested();
            if (!attempts.Stands(pending))
            {
                throw ConsentRules.Invalid;
            }
            if (pending.UserId is not { } user)
            {
                var signedIn = await sender.Send(
                    new SignInUserCommand(command.Provider, account.Subject, account.Email),
                    ct
                );
                return new(pending.Destination, signedIn);
            }
            await vault.Save(user, account.Grant ?? throw ConsentRules.Invalid, ct);
            return new(pending.Destination, null);
        }
        catch (ApiErrorException error) when (ConsentRules.Explained(error))
        {
            throw;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            throw ConsentRules.Invalid;
        }
        finally
        {
            attempts.Finish(pending);
        }
    }

    private static bool Mine(PendingConsent item, CompleteConsentCommand command) =>
        item.Browser == command.Browser
        && item.Provider.Id == command.Provider
        && item.Attempt.Callback == command.Origin + SessionCookies.CallbackPath(command.Provider);
}
