using System.Threading.RateLimiting;
using DayByDay.Security.Business.Session.OAuth;

namespace DayByDay.Api.Host.Configuration;

// The rate limits of the public OAuth routes (registration, token, revocation and the two metadata documents).
// They are the only routes an unknown caller reaches, so one noisy caller must not use up the quota of the others.
// A request counts against three limits, checked in this order so that a refusal early on spends nothing later:
//   1. its address, 60 a minute (see McpIngress.ClientAddress for which address that is),
//   2. its client_id, 30 a minute, read from the form of a token or revocation request,
//   3. the general ceiling of 120 a minute that the partition named "oauth" of the host's limiter enforces.
// The first two are checked by this class, in a middleware that runs just before the host's limiter, because both
// need to wait for the connector check and for the request form. The framework's limiter only acquires without
// waiting first, so it cannot do that. The ceiling is the limiter the host already had.
public sealed class OAuthRateLimits : IDisposable
{
    public const int PerAddress = 60;
    public const int PerClient = 30;
    public const int Ceiling = 120;
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    private readonly PartitionedRateLimiter<string> addresses = Create(PerAddress);
    private readonly PartitionedRateLimiter<string> clients = Create(PerClient);

    private static PartitionedRateLimiter<string> Create(int limit) =>
        PartitionedRateLimiter.Create<string, string>(key =>
            RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = Window,
            })
        );

    public static bool Applies(HttpContext context) =>
        OAuthRoutes.IsMachine(context.Request.Path.Value, context.Request.Method);

    // A client_id is an identifier the server issued, so it has a plain shape. Any other text is counted as one
    // client, which keeps a caller from making a partition out of arbitrary text.
    internal static string? Shape(string? clientId) =>
        clientId == null ? null
        : clientId is { Length: > 0 and <= 128 }
        && clientId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
            ? clientId
        : "malformed";

    // Null when the request may go on. Otherwise the limit that refused it and the seconds until it opens again.
    public async ValueTask<(int Limit, int Seconds)?> Refuse(HttpContext context, McpIngress ingress)
    {
        var address = addresses.AttemptAcquire(await ingress.ClientAddress(context));
        if (!address.IsAcquired)
        {
            return (PerAddress, Seconds(address));
        }
        if (await ClientId(context) is { } id)
        {
            var client = clients.AttemptAcquire(id);
            if (!client.IsAcquired)
            {
                return (PerClient, Seconds(client));
            }
        }
        return null;
    }

    private static int Seconds(RateLimitLease lease) =>
        lease.TryGetMetadata(MetadataName.RetryAfter, out var after)
            ? Math.Max(1, (int)Math.Ceiling(after.TotalSeconds))
            : (int)Window.TotalSeconds;

    // The form of a token or revocation request is at most the 64 KiB that Kestrel allows. Reading it here
    // caches it for the controller, which reads the same form.
    private static async ValueTask<string?> ClientId(HttpContext context)
    {
        var request = context.Request;
        if (request.Method != "POST" || !request.HasFormContentType)
        {
            return null;
        }
        try
        {
            var form = await request.ReadFormAsync(context.RequestAborted);
            return form.TryGetValue("client_id", out var values) && values.Count == 1
                ? Shape(values[0])
                : null;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or BadHttpRequestException)
        {
            // The controller reads the same form and answers the same failure.
            return null;
        }
    }

    public void Dispose()
    {
        addresses.Dispose();
        clients.Dispose();
    }
}
