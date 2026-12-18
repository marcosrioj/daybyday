using System.Text.Json;
using DayByDay.Models.Security.Dtos.WebAuthn;

namespace DayByDay.Security.Business.WebAuthn.Abstractions;

public interface IWebAuthnService
{
    Task<WebAuthnStatusDto> Status(CancellationToken ct);
    Task<WebAuthnOptionsDto> Options(
        WebAuthnOptionsRequestDto request,
        string? sessionToken,
        CancellationToken ct
    );
    Task<JsonElement> RegisterOptions(CancellationToken ct);
    Task<bool> Configure(WebAuthnConfigureRequestDto request, string? sessionToken, CancellationToken ct);
}
