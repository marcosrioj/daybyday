namespace DayByDay.Models.Security.Dtos.Integrations;

// One provider the user can connect an account of. Configured says whether the host has a client for it. A connected
// account that NeedsReconnect cannot be used until the user connects it again.
public sealed record IntegrationDto(
    string Provider,
    string Name,
    bool Configured,
    bool Connected,
    bool NeedsReconnect,
    string? Email,
    DateTimeOffset? ConnectedUtc,
    IntegrationCapabilityDto[] Capabilities
);
