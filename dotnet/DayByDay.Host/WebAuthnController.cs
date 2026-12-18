using System.Security.Cryptography;
using System.Text.Json;
using DayByDay.Security;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace DayByDay.Host;

[ApiController, Route("api/webauthn")]
public sealed class WebAuthnController(Access access, Machine machine, Vault vault, WebAuthn factor, NpgsqlDataSource db) : ControllerBase
{
    private async Task<bool> Enabled(CancellationToken ct) =>
        machine.Owner(await access.ReadOwner(ct) ?? throw ApiErrorException.Denied).Factor != null;

    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken ct) => Ok(new { enabled = await Enabled(ct) });

    [HttpPost("options")]
    public async Task<IActionResult> Options(OptionsRequest request, CancellationToken ct)
    {
        if (request.Disable)
            vault.Authorize(Request.Cookies[SessionController.Cookie]);
        var required = await Enabled(ct);
        return Ok(new
        {
            required,
            options = required ? (JsonElement?)factor.Options(request.Disable) : null
        });
    }

    [HttpPost("register-options")]
    public async Task<IActionResult> RegisterOptions(CancellationToken ct)
    {
        if (await Enabled(ct))
            throw ApiErrorException.Conflict;
        return Ok(factor.RegisterOptions());
    }

    [HttpPost("configure")]
    public Task<bool> Configure(FactorRequest request, CancellationToken ct) =>
        access.Attempt(request.Enabled ? "webauthn.enable" : "webauthn.disable", async () =>
        {
            var raw = await access.ReadOwner(ct) ?? throw ApiErrorException.Denied;
            var owner = machine.Owner(raw);
            if ((owner.Factor != null) == request.Enabled)
                throw ApiErrorException.Conflict;
            var dek = await owner.Unlock(request.Passphrase);
            try
            {
                if (!vault.Matches(dek))
                    throw ApiErrorException.Denied;
                byte[]? updated = null;
                if (request.Enabled)
                    updated = await factor.Register(request.Credential, ct);
                else
                    await factor.Verify(owner.Factor!, request.Credential, ct, disable: true);
                var next = await owner.Wrap(request.Passphrase, owner.Idle, dek);
                vault.Authorize(Request.Cookies[SessionController.Cookie]);
                await using var q = db.CreateCommand("update security.owner set envelope=$1 where envelope=$2");
                q.Parameters.AddWithValue(machine.SignOwner(next with
                {
                    Factor = updated
                }));
                q.Parameters.AddWithValue(raw);
                if (await q.ExecuteNonQueryAsync(ct) != 1)
                    throw ApiErrorException.Conflict;
                vault.Lock();
                return true;
            }
            finally { CryptographicOperations.ZeroMemory(dek); }
        }, ct);
}
