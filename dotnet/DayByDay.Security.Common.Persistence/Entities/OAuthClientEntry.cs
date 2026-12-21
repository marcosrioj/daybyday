namespace DayByDay.Security.Common.Persistence.Entities;

// A public client that registered itself. It holds no secret and can do nothing until the owner approves it.
public sealed class OAuthClientEntry
{
    public Guid Id { get; set; }
    public required string ClientId { get; set; }
    public required string Name { get; set; }
    public required string RedirectUrisJson { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? LastUsedUtc { get; set; }
}
