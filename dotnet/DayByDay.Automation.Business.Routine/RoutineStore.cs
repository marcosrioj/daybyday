using DayByDay.Security;
using Npgsql;

namespace DayByDay.Automation;

internal sealed class RoutineStore(NpgsqlConnection connection, Machine machine, Vault vault, TimeProvider clock)
{
    private static readonly (string Kind, string Name, string Cron)[] Templates = [
        ("plan","Planejar meu dia","0 8 * * *"),("review","Revisar pendências","0 17 * * 1-5"),("weekly","Revisão semanal","0 16 * * 5")];

    public async Task<NpgsqlTransaction> Begin(CancellationToken ct)
    {
        await connection.OpenAsync(ct);
        var tx = await connection.BeginTransactionAsync(ct);
        // All effects are short local transactions. PostgreSQL releases this lock on crash.
        await new NpgsqlCommand("select pg_advisory_xact_lock(7443002)", connection).ExecuteNonQueryAsync(ct);
        return tx;
    }
    public async Task<List<Schedule>> All(CancellationToken ct)
    {
        List<Schedule> rows = [];
        await using (var q = new NpgsqlCommand("select id,version,definition from automation.routines order by id limit 64", connection))
        await using (var r = await q.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                var s = machine.Verify<Schedule>($"schedule/{r.GetGuid(0)}/{r.GetInt32(1)}", (byte[])r[2]);
                rows.Add(s);
            }
        }
        if (rows.Count == 0 && vault.Active)
        {
            foreach (var (kind, name, cron) in Templates)
            {
                var s = Prepare(new(Guid.NewGuid(), 0, kind, name, cron, "America/Vancouver", true, []));
                await Store(s, true, ct);
                rows.Add(s);
            }
        }
        return rows;
    }
    public Routine ToView(Schedule s) => new(s.Id, s.Version, s.Kind, vault.Decrypt<string>($"name/{s.Id}/{s.Version}", s.Name), s.Cron, s.Zone, s.Paused,
        Timeline.Preview(s.Cron, s.Zone, clock.GetUtcNow()));
    public Schedule Prepare(Routine r)
    {
        if (r.Id == Guid.Empty || r.Version < 0 || r.Kind is not ("plan" or "review" or "weekly") || string.IsNullOrWhiteSpace(r.Name) || r.Name.Length > 80)
            throw new ApiErrorException("invalid_routine");
        var next = Timeline.Preview(r.Cron, r.Zone, clock.GetUtcNow())[0];
        return new(r.Id, r.Version + 1, r.Kind, vault.Encrypt($"name/{r.Id}/{r.Version + 1}", r.Name), r.Cron, r.Zone, r.Paused, next);
    }
    public async Task Store(Schedule s, bool create, CancellationToken ct, bool advanceOnly = false)
    {
        await using var q = new NpgsqlCommand(create ? "insert into automation.routines(id,version,definition,snapshot) values ($1,$2,$3,$4)" :
            advanceOnly ? "update automation.routines set definition=$3 where id=$1 and version=$2" :
            "update automation.routines set version=$2,definition=$3,snapshot=$4 where id=$1", connection);
        q.Parameters.AddWithValue(s.Id);
        q.Parameters.AddWithValue(s.Version);
        q.Parameters.AddWithValue(machine.Protect($"schedule/{s.Id}/{s.Version}", s));
        if (!advanceOnly)
            q.Parameters.AddWithValue(vault.Encrypt($"snapshot/{s.Id}/{s.Version}", ToView(s) with
            {
                Paused = true,
                NextUtc = []
            }));
        await q.ExecuteNonQueryAsync(ct);
    }

    public async Task Queue(Schedule s, Guid id, DateTimeOffset at, bool simulate, bool manual, CancellationToken ct)
    {
        if (id == Guid.Empty)
            throw new ApiErrorException("invalid_id");
        var ticket = new Ticket(s.Id, s.Version, s.Kind, s.Zone, at, simulate, clock.GetUtcNow() - at > TimeSpan.FromMinutes(1));
        await using var q = new NpgsqlCommand("""
         insert into automation.runs(id,routine_id,scheduled_utc,status,ticket)
         values ($1,$2,$3,$4,$5) on conflict do nothing
         """, connection);
        q.Parameters.AddWithValue(id);
        q.Parameters.AddWithValue(s.Id);
        q.Parameters.AddWithValue(at);
        q.Parameters.AddWithValue(vault.Active ? "queued" : "waiting_for_unlock");
        q.Parameters.AddWithValue(machine.Protect($"run/{id}", ticket));
        if (await q.ExecuteNonQueryAsync(ct) == 0 && manual)
        {
            await using var previous = new NpgsqlCommand("select ticket from automation.runs where id=$1", connection);
            previous.Parameters.AddWithValue(id);
            if (await previous.ExecuteScalarAsync(ct) is not byte[] bytes ||
                machine.Verify<Ticket>($"run/{id}", bytes) is not { } old || old.RoutineId != s.Id || old.Simulate != simulate || old.Version != s.Version)
                throw ApiErrorException.Conflict;
        }
    }
    public async Task<Run[]> Runs(CancellationToken ct)
    {
        await using var q = new NpgsqlCommand("""
         select id,routine_id,scheduled_utc,finished_utc,status,result from automation.runs
         order by scheduled_utc desc,id limit 100
         """, connection);
        await using var r = await q.ExecuteReaderAsync(ct);
        List<Run> runs = [];
        while (await r.ReadAsync(ct))
        {
            var id = r.GetGuid(0);
            runs.Add(new(id, r.GetGuid(1), r.GetDateTime(2), r.IsDBNull(3) ? null : r.GetDateTime(3), r.GetString(4),
                r.IsDBNull(5) ? "" : vault.Decrypt<Outcome>($"result/{id}", (byte[])r[5]).Summary));
        }
        return runs.ToArray();
    }
}
