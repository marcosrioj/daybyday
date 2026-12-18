using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Business.WebAuthn.Abstractions;
using DayByDay.Security.Common.Persistence.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.WebAuthn.Queries.GetRegistrationOptions;

public sealed class WebAuthnGetRegistrationOptionsQueryHandler(
    IOwnerEnvelopeStore owners,
    IWebAuthnCeremony ceremony
) : IRequestHandler<WebAuthnGetRegistrationOptionsQuery, JsonElement>
{
    public async Task<JsonElement> Handle(WebAuthnGetRegistrationOptionsQuery query, CancellationToken ct)
    {
        if ((await owners.Read(ct)).Owner.Factor != null)
        {
            throw ApiErrorException.Conflict;
        }

        return ceremony.RegisterOptions();
    }
}
