namespace DayByDay.Security.Common.Persistence.Abstractions;

public interface ISecurityAuditStore
{
    Task Audit(string scope, string outcome, Guid correlation, CancellationToken ct);
}
