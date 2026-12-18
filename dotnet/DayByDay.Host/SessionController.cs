using DayByDay.Security;
using Microsoft.AspNetCore.Mvc;
namespace DayByDay.Host;

public sealed record SetupRequest(string Bootstrap, string Passphrase, string RecoveryKey);
public sealed record UnlockRequest(string Passphrase);
public sealed record ChangeRequest(string Passphrase, string NewPassphrase, int IdleMinutes);
public sealed record GrantRequest(string Passphrase, bool Enabled);

[ApiController, Route("api/session")]
public sealed class SessionController(Access access, Vault vault) : ControllerBase
{
    public const string Cookie = "__Host-Day";
    public const string Anti = "__Host-Anti";
    private static CookieOptions Options() => new() { Secure = true, HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/" };
    private IActionResult Issued(string token)
    {
        Response.Cookies.Append(Cookie, token, Options());
        Response.Cookies.Append(Anti, Crypto.Token(), Options());
        return Ok(true);
    }
    [HttpGet]
    public async Task<IActionResult> Session(CancellationToken ct)
    {
        var csrf = Request.Cookies[Anti];
        if (csrf?.Length != 64)
        {
            csrf = Crypto.Token();
            Response.Cookies.Append(Anti, csrf, Options());
        }
        var unlocked = false;
        try
        {
            vault.Authorize(Request.Cookies[Cookie]);
            unlocked = true;
        }
        catch (ApiErrorException) { }
        return Ok(new
        {
            csrf,
            initialized = await access.ReadOwner(ct) != null,
            unlocked,
            idleMinutes = unlocked ? vault.Idle : 5
        });
    }
    [HttpPost("setup")]
    public async Task<IActionResult> Setup(SetupRequest body, CancellationToken ct) =>
        Issued(await access.Attempt("setup", () => access.Setup(body.Bootstrap, body.Passphrase, body.RecoveryKey, ct), ct));
    [HttpPost("unlock")]
    public async Task<IActionResult> Unlock(UnlockRequest body, CancellationToken ct) =>
        Issued(await access.Attempt("unlock", () => access.Unlock(body.Passphrase, ct), ct));
    [HttpPost("change")]
    public async Task<bool> Change(ChangeRequest body, CancellationToken ct) =>
        await access.Attempt("change", async () => { await access.Reauthenticate(body.Passphrase, ct, body.NewPassphrase, body.IdleMinutes); return true; }, ct);
    [HttpPost("lock")]
    public bool Lock()
    {
        vault.Lock();
        Response.Cookies.Delete(Cookie, Options());
        return true;
    }
    [HttpPost("activity")]
    public bool Activity()
    {
        vault.Authorize(Request.Cookies[Cookie], activity: true);
        return true;
    }
    [HttpGet("/api/muse")]
    public async Task<IActionResult> Profile(CancellationToken ct)
    {
        var grant = await access.Current(ct);
        return Ok(new
        {
            enabled = grant != null,
            expiresUtc = grant?.ExpiresUtc
        });
    }
    [HttpPost("/api/muse")]
    public async Task<IActionResult> Configure(GrantRequest body, CancellationToken ct)
    {
        var token = await access.Attempt("muse", async () =>
        {
            await access.Reauthenticate(body.Passphrase, ct);
            return await access.Rotate(body.Enabled, ct);
        }, ct);
        return Ok(new
        {
            token
        });
    }
}
