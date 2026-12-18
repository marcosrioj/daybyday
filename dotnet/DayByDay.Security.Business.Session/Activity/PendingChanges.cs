namespace DayByDay.Security.Business.Session.Activity;

// MCP transport and tool services can have separate DI scopes in one HTTP request.
internal sealed class PendingChanges(Guid id, string action)
{
    public Guid Id { get; } = id;
    public string Action { get; } = action;
    public string? Json { get; set; }
}
