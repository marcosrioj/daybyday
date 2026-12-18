using DayByDay.Automation.Business.Run.Abstractions;
using DayByDay.Automation.Business.Run.Models;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security;
using Npgsql;
using NpgsqlTypes;

namespace DayByDay.Automation.Business.Run.Persistence;

internal sealed class RunStore(NpgsqlConnection connection, Machine machine, Vault vault, TimeProvider clock) : IRunStore
{
    public async Task<bool> Enqueue(Schedule schedule, Guid id, DateTimeOffset atUtc, bool simulate, CancellationToken ct)
    {
        var ticket = new Ticket(schedule.Id, schedule.Version, schedule.Kind, schedule.Zone, atUtc, simulate,
            clock.GetUtcNow() - atUtc > TimeSpan.FromMinutes(1));
        await using var command = new NpgsqlCommand("""
            insert into automation.runs(id,routine_id,scheduled_utc,status,ticket)
            values ($1,$2,$3,$4,$5) on conflict do nothing
            """, connection);
        command.Parameters.AddWithValue(id);
        command.Parameters.AddWithValue(schedule.Id);
        command.Parameters.AddWithValue(atUtc);
        command.Parameters.AddWithValue(vault.Active ? "queued" : "waiting_for_unlock");
        command.Parameters.AddWithValue(machine.Protect($"run/{id}", ticket));
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }

    public async Task<Ticket?> GetTicket(Guid id, CancellationToken ct)
    {
        await using var query = new NpgsqlCommand("select ticket from automation.runs where id=$1", connection);
        query.Parameters.AddWithValue(id);
        return await query.ExecuteScalarAsync(ct) is byte[] { Length: > 0 } bytes
            ? machine.Verify<Ticket>($"run/{id}", bytes)
            : null;
    }

    public async Task<RunState> GetForUpdate(Guid id, CancellationToken ct)
    {
        await using var query = new NpgsqlCommand("""
            select status,ticket,result,routine_id from automation.runs where id=$1 for update
            """, connection);
        query.Parameters.AddWithValue(id);
        await using var row = await query.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct))
            throw new ApiErrorException("missing_run", 404);
        // Recovery intentionally invalidates old capabilities.
        if (row[1] is not byte[] { Length: > 0 } bytes)
            throw ApiErrorException.Conflict;
        var ticket = machine.Verify<Ticket>($"run/{id}", bytes);
        if (ticket.RoutineId != row.GetGuid(3))
            throw ApiErrorException.Conflict;
        var result = row.IsDBNull(2) ? null : vault.Decrypt<Outcome>($"result/{id}", (byte[])row[2]);
        return new(row.GetString(0), ticket, result);
    }

    public async Task SetStatus(Guid id, string status, Outcome? result, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            update automation.runs set status=$2,
            finished_utc=case when $2='waiting_for_approval' then null else $3 end, result=$4 where id=$1
            """, connection);
        command.Parameters.AddWithValue(id);
        command.Parameters.AddWithValue(status);
        command.Parameters.AddWithValue(clock.GetUtcNow());
        command.Parameters.AddWithValue(NpgsqlDbType.Bytea, result == null ? DBNull.Value : vault.Encrypt($"result/{id}", result));
        if (await command.ExecuteNonQueryAsync(ct) != 1)
            throw ApiErrorException.Conflict;
    }
}
