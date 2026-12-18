using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.Abstractions;
using DayByDay.Security.Portal.Business.WebAuthn.Abstractions;
using MediatR;
using System.Text.Json;

namespace DayByDay.Security.Portal.Business.WebAuthn.Queries.GetRegistrationOptions;

public sealed class WebAuthnGetRegistrationOptionsQueryHandler(IOwnerEnvelopeStore owners, IWebAuthnCeremony ceremony)
    : IRequestHandler<WebAuthnGetRegistrationOptionsQuery, JsonElement>
{
    public async Task<JsonElement> Handle(WebAuthnGetRegistrationOptionsQuery query, CancellationToken ct)
    {
        if ((await owners.Read(ct)).Owner.Factor != null)
            throw ApiErrorException.Conflict;
        return ceremony.RegisterOptions();
    }
}
