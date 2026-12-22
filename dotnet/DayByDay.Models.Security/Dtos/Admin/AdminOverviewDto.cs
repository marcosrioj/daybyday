namespace DayByDay.Models.Security.Dtos.Admin;

public sealed record AdminOverviewDto(
    int Users,
    int DisabledUsers,
    int AssistantConnections,
    bool SignupOpen,
    bool OAuthEnabled,
    bool SyncEnabled,
    int SavedVariables,
    DeploymentDto Deployment,
    StorageDto Storage
);
