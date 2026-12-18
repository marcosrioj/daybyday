using DayByDay.Models.Security.Dtos.WebAuthn;
using System.Text.Json;

namespace DayByDay.Security.Portal.Business.WebAuthn.Abstractions;

public interface IWebAuthnService
{
    Task<WebAuthnStatusDto> Status(CancellationToken ct);
    Task<WebAuthnOptionsDto> Options(WebAuthnOptionsRequestDto request, string? sessionToken, CancellationToken ct);
    Task<JsonElement> RegisterOptions(CancellationToken ct);
    Task<bool> Configure(WebAuthnConfigureRequestDto request, string? sessionToken, CancellationToken ct);
}
