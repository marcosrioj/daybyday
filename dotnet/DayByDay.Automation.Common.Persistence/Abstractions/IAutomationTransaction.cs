using Microsoft.EntityFrameworkCore.Storage;

namespace DayByDay.Automation.Common.Persistence.Abstractions;

public interface IAutomationTransaction
{
    Task<IDbContextTransaction> Begin(CancellationToken ct);
}
