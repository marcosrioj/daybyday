namespace DayByDay.Models.Security.Dtos.Admin;

public sealed record AdminOverviewDto(
    int Members,
    int DisabledMembers,
    int AssistantConnections,
    bool SignupOpen,
    bool OAuthEnabled,
    bool StaticKeyEnabled,
    bool SyncEnabled,
    int SavedVariables,
    DeploymentDto Deployment,
    StorageDto Storage
);
