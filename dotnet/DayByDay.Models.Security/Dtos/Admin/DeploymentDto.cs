namespace DayByDay.Models.Security.Dtos.Admin;

// Settings of the host that need a restart or a new tunnel. Admin shows them and does not change them.
public sealed record DeploymentDto(string WebOrigin, string McpOrigin, int McpPort, bool OpenAiCallbackOpen);
