using DayByDay.Models.Security.Dtos.WebAuthn;
using DayByDay.Security.Business.WebAuthn.Abstractions;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.Abstractions;
using MediatR;

namespace DayByDay.Security.Business.WebAuthn.Queries.GetAssertionOptions;

public sealed class WebAuthnGetAssertionOptionsQueryHandler(
    IOwnerEnvelopeStore owners,
    Vault vault,
    IWebAuthnCeremony ceremony
) : IRequestHandler<WebAuthnGetAssertionOptionsQuery, WebAuthnOptionsDto>
{
    public async Task<WebAuthnOptionsDto> Handle(WebAuthnGetAssertionOptionsQuery query, CancellationToken ct)
    {
        if (query.Request.Disable)
        {
            vault.Authorize(query.SessionToken);
        }

        var required = (await owners.Read(ct)).Owner.Factor != null;
        return new WebAuthnOptionsDto
        {
            Required = required,
            Options = required ? ceremony.Options(query.Request.Disable) : null,
        };
    }
}
