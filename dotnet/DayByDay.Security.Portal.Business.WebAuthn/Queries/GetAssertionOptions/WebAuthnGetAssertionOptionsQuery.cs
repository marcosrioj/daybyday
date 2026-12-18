using DayByDay.Models.Security.Dtos.WebAuthn;
using MediatR;

namespace DayByDay.Security.Portal.Business.WebAuthn.Queries.GetAssertionOptions;

public sealed class WebAuthnGetAssertionOptionsQuery : IRequest<WebAuthnOptionsDto>
{
    public required WebAuthnOptionsRequestDto Request
    {
        get; init;
    }
    public required string? SessionToken
    {
        get; init;
    }
}
