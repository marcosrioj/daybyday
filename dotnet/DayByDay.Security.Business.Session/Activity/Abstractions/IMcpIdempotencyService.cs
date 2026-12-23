namespace DayByDay.Security.Business.Session.Activity.Abstractions;

// Remembers the reply of each keyed MCP call for 24 hours, so a retry returns that reply instead of creating a second
// record. Each user has their own keys.
public interface IMcpIdempotencyService
{
    // The reply of the same earlier call, or null when this call has to run.
    Task<string?> Reserve(string key, string action, string hash, CancellationToken ct);

    Task<bool> Complete(string key, string reply, CancellationToken ct);

    // Only for a call that certainly changed nothing, such as a rejected request. A retry may use the key.
    Task<bool> Abandon(string key, CancellationToken ct);
}
