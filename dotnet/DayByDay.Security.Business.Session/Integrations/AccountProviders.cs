using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.Session.Integrations.Abstractions;

namespace DayByDay.Security.Business.Session.Integrations;

// The providers this installation knows, in the order they were registered.
public sealed class AccountProviders(IEnumerable<IAccountProvider> providers)
{
    public IAccountProvider[] All { get; } = [.. providers];

    public IAccountProvider? Find(string? id) =>
        All.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));

    // A provider that can be used now, for the purpose the person chose.
    public IAccountProvider Require(string? id, ConsentPurpose purpose)
    {
        var provider = Find(id);
        if (provider == null || purpose == ConsentPurpose.SignIn && !provider.SignIn)
        {
            throw new ApiErrorException("provider_unknown", 404);
        }
        return provider.Configured ? provider : throw new ApiErrorException("provider_not_configured", 409);
    }
}
