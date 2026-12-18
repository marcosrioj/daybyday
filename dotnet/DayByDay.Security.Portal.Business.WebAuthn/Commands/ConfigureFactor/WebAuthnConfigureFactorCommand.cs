using DayByDay.Models.Security.Dtos.WebAuthn;
using MediatR;

namespace DayByDay.Security.Portal.Business.WebAuthn.Commands.ConfigureFactor;

public sealed class WebAuthnConfigureFactorCommand : IRequest<bool>
{
    public required WebAuthnConfigureRequestDto Request
    {
        get; init;
    }
    public required string? SessionToken
    {
        get; init;
    }
}
