using DayByDay.Models.Security.Dtos.WebAuthn;
using DayByDay.Security.Common.Persistence.Abstractions;
using MediatR;

namespace DayByDay.Security.Portal.Business.WebAuthn.Queries.GetFactorStatus;

public sealed class WebAuthnGetFactorStatusQueryHandler(IOwnerEnvelopeStore owners)
    : IRequestHandler<WebAuthnGetFactorStatusQuery, WebAuthnStatusDto>
{
    public async Task<WebAuthnStatusDto> Handle(WebAuthnGetFactorStatusQuery query, CancellationToken ct) =>
        new()
        {
            Enabled = (await owners.Read(ct)).Owner.Factor != null
        };
}
