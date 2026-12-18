using DayByDay.Automation.Common.Domain.BusinessRules.Routine;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Automation.Common.Persistence.Abstractions;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security;
using Npgsql;

namespace DayByDay.Automation.Common.Persistence.Repositories;

internal sealed class RoutineRepository(NpgsqlConnection connection, Machine machine, Vault vault) : IRoutineRepository
{
    public async Task<int> Count(CancellationToken ct)
    {
        await using var query = new NpgsqlCommand("select count(*) from automation.routines", connection);
        return Convert.ToInt32(await query.ExecuteScalarAsync(ct));
    }

    public async Task<Schedule?> Get(Guid id, CancellationToken ct)
    {
        await using var query = new NpgsqlCommand("select id,version,definition from automation.routines where id=$1", connection);
        query.Parameters.AddWithValue(id);
        await using var reader = await query.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader) : null;
    }

    public async Task<IReadOnlyList<Schedule>> List(CancellationToken ct)
    {
        // A single read needs no scheduler lock. The worker joins its existing transaction.
        if (connection.State == System.Data.ConnectionState.Closed)
            await connection.OpenAsync(ct);
        await using var query = new NpgsqlCommand("select id,version,definition from automation.routines order by id limit $1", connection);
        query.Parameters.AddWithValue(RoutineRules.MaximumCount);
        await using var reader = await query.ExecuteReaderAsync(ct);
        List<Schedule> schedules = [];
        while (await reader.ReadAsync(ct))
            schedules.Add(Read(reader));
        return schedules;
    }

    public async Task Insert(RoutineDefinition definition, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            insert into automation.routines(id,version,definition,snapshot)
            values ($1,$2,$3,$4) on conflict (id) do nothing
            """, connection);
        await PersistDefinition(command, definition, ct);
    }

    public async Task Update(RoutineDefinition definition, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            update automation.routines set version=$2,definition=$3,snapshot=$4
            where id=$1 and version=$2-1
            """, connection);
        await PersistDefinition(command, definition, ct);
    }

    public async Task Advance(Schedule schedule, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            update automation.routines set definition=$3 where id=$1 and version=$2
            """, connection);
        BindSchedule(command, schedule);
        if (await command.ExecuteNonQueryAsync(ct) != 1)
            throw ApiErrorException.Conflict;
    }

    private Schedule Read(NpgsqlDataReader reader) =>
        machine.Verify<Schedule>($"schedule/{reader.GetGuid(0)}/{reader.GetInt32(1)}", (byte[])reader[2]);

    private async Task PersistDefinition(NpgsqlCommand command, RoutineDefinition definition, CancellationToken ct)
    {
        var name = vault.Encrypt($"name/{definition.Id}/{definition.Version}", definition.Name);
        BindSchedule(command, new Schedule(definition.Id, definition.Version, definition.Kind, name,
            definition.Cron, definition.Zone, definition.Paused, definition.NextUtc));
        var snapshot = new RoutineSnapshot(definition.Id, definition.Version, definition.Kind, definition.Name,
            definition.Cron, definition.Zone, true, []);
        command.Parameters.AddWithValue(vault.Encrypt($"snapshot/{definition.Id}/{definition.Version}", snapshot));
        if (await command.ExecuteNonQueryAsync(ct) != 1)
            throw ApiErrorException.Conflict;
    }

    private void BindSchedule(NpgsqlCommand command, Schedule schedule)
    {
        command.Parameters.AddWithValue(schedule.Id);
        command.Parameters.AddWithValue(schedule.Version);
        command.Parameters.AddWithValue(machine.Protect($"schedule/{schedule.Id}/{schedule.Version}", schedule));
    }
}
