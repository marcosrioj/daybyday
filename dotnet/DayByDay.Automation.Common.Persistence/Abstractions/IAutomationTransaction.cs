using Npgsql;

namespace DayByDay.Automation.Common.Persistence.Abstractions;

public interface IAutomationTransaction
{
    Task<NpgsqlTransaction> Begin(CancellationToken ct);
}
