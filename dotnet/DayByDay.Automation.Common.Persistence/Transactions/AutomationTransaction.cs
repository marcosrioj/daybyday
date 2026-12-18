using System.Data;
using DayByDay.Automation.Common.Persistence.Abstractions;
using Npgsql;

namespace DayByDay.Automation.Common.Persistence.Transactions;

internal sealed class AutomationTransaction(NpgsqlConnection connection) : IAutomationTransaction
{
    public async Task<NpgsqlTransaction> Begin(CancellationToken ct)
    {
        if (connection.State == ConnectionState.Closed)
            await connection.OpenAsync(ct);
        var transaction = await connection.BeginTransactionAsync(ct);
        try
        {
            // Serialize schedule changes and their effects until the enclosing transaction ends.
            await using var command = new NpgsqlCommand("select pg_advisory_xact_lock(7443002)", connection);
            await command.ExecuteNonQueryAsync(ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
