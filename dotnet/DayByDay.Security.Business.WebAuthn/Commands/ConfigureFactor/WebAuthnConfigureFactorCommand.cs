using DayByDay.Models.Security.Dtos.WebAuthn;
using MediatR;

namespace DayByDay.Security.Business.WebAuthn.Commands.ConfigureFactor;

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
