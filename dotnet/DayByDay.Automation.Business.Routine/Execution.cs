using DayByDay.Planning;
using DayByDay.Security;
using Npgsql;

namespace DayByDay.Automation;

internal sealed class Execution(NpgsqlConnection connection, Machine machine, Vault vault, TimeProvider clock, TaskItemService planning, Evaluation evaluation)
{
    public async Task Tick(RoutineStore store, List<Schedule> rows, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        foreach (var s in rows.Where(s => !s.Paused && s.NextUtc <= now))
        {
            await store.Queue(s, Guid.NewGuid(), s.NextUtc, false, false, ct);
            await store.Store(s with
            {
                NextUtc = Timeline.Preview(s.Cron, s.Zone, now)[0]
            }, false, ct, advanceOnly: true);
        }
        if (!vault.Active)
        {
            await new NpgsqlCommand("update automation.runs set status='waiting_for_unlock' where status='queued'", connection).ExecuteNonQueryAsync(ct);
            return;
        }
        using var work = CancellationTokenSource.CreateLinkedTokenSource(ct, vault.Authorize(null, true));
        work.CancelAfter(TimeSpan.FromSeconds(15));
        await using var next = new NpgsqlCommand("""
            select id from automation.runs where status in ('queued','waiting_for_unlock')
            order by scheduled_utc,id limit 1 for update skip locked
            """, connection);
        if (await next.ExecuteScalarAsync(ct) is not Guid id)
            return;
        await new NpgsqlCommand("savepoint execute_run", connection).ExecuteNonQueryAsync(ct);
        try
        {
            await Act(id, "process", rows, work.Token);
            work.Token.ThrowIfCancellationRequested();
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Roll back the effect, not the queue reservation. One bad ticket must not starve other jobs.
            await new NpgsqlCommand("rollback to savepoint execute_run", connection).ExecuteNonQueryAsync(ct);
            await using var failed = new NpgsqlCommand(vault.Active ?
                "update automation.runs set status='failed',finished_utc=now() where id=$1" :
                "update automation.runs set status='waiting_for_unlock' where id=$1", connection);
            failed.Parameters.AddWithValue(id);
            await failed.ExecuteNonQueryAsync(ct);
        }
    }

    public async Task Act(Guid id, string action, List<Schedule> rows, CancellationToken ct)
    {
        string state;
        Ticket ticket;
        Outcome? output;
        await using (var q = new NpgsqlCommand("select status,ticket,result,routine_id from automation.runs where id=$1 for update", connection))
        {
            q.Parameters.AddWithValue(id);
            await using var r = await q.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw new ApiErrorException("missing_run", 404);
            state = r.GetString(0);
            ticket = machine.Verify<Ticket>($"run/{id}", (byte[])r[1]);
            if (ticket.RoutineId != r.GetGuid(3))
                throw ApiErrorException.Conflict;
            output = r.IsDBNull(2) ? null : vault.Decrypt<Outcome>($"result/{id}", (byte[])r[2]);
        }
        bool current = rows.Any(s => s.Id == ticket.RoutineId && s.Version == ticket.Version);
        switch (action)
        {
            case "cancel" when state is "queued" or "waiting_for_unlock":
                state = "cancelled";
                break;
            case "reject" when state == "waiting_for_approval":
                state = "rejected";
                break;
            case "approve" when state == "waiting_for_approval" && current && output != null && ticket.Kind == "review" && !ticket.Simulate:
                if (output.ExpiresUtc <= clock.GetUtcNow())
                    throw ApiErrorException.Conflict;
                foreach (var item in output.Changes)
                    await planning.Save(item, false, ct);
                state = "completed";
                break;
            case "process" when state is "queued" or "waiting_for_unlock":
                if (!current || output != null)
                {
                    state = "cancelled";
                    break;
                }
                await using (var failures = new NpgsqlCommand("select count(*) from automation.runs where status='failed' and scheduled_utc >= $1", connection))
                {
                    failures.Parameters.AddWithValue(clock.GetUtcNow().AddDays(-7));
                    output = await evaluation.Calculate(ticket, ticket.Simulate ? 0 : Convert.ToInt32(await failures.ExecuteScalarAsync(ct)), ct);
                }
                state = !ticket.Simulate && output.Changes.Length > 0 ? "waiting_for_approval" : "completed";
                if (ticket.Kind == "weekly" && !ticket.Simulate)
                    await planning.Save(new(id, "Revisão semanal", output.Summary, Kind: "note"), true, ct);
                break;
            default:
                throw ApiErrorException.Conflict;
        }
        await using var update = new NpgsqlCommand("""
            update automation.runs set status=$2,finished_utc=case when $2='waiting_for_approval' then null else $3 end,
            result=$4 where id=$1
            """, connection);
        update.Parameters.AddWithValue(id);
        update.Parameters.AddWithValue(state);
        update.Parameters.AddWithValue(clock.GetUtcNow());
        update.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Bytea, output == null ? DBNull.Value : vault.Encrypt($"result/{id}", output));
        await update.ExecuteNonQueryAsync(ct);
    }
}
