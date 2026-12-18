using System.Security.Cryptography;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Security;
using Npgsql;

namespace DayByDay.Tools.Maintenance;

public static class Maintenance
{
    public static async Task Run(string operation, NpgsqlDataSource db, Machine machine)
    {
        await using var connection = await db.OpenConnectionAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await new NpgsqlCommand("select pg_advisory_xact_lock(7443001)", connection).ExecuteNonQueryAsync();
        switch (operation)
        {
            case "--rotate-key":
                await Rotation.Run(connection, machine);
                break;
            case "--migrate":
                await Migrate(connection);
                break;
            case "--verify-kit":
            case "--recover-kit":
                await VerifyKit(connection, operation == "--recover-kit" ? machine : null);
                break;
            default:
                throw new ArgumentException();
        }
        await tx.CommitAsync();
        Console.WriteLine("OK");
    }

    private static async Task Migrate(NpgsqlConnection connection)
    {
        if (await new NpgsqlCommand("select to_regclass('security.migrations') is null", connection).ExecuteScalarAsync() is true)
        {
            await using var stream = typeof(Maintenance).Assembly.GetManifestResourceStream("DayByDay.Tools.Maintenance.Migrations.001.sql")!;
            using var input = new StreamReader(stream);
            await new NpgsqlCommand(await input.ReadToEndAsync(), connection).ExecuteNonQueryAsync();
        }
        foreach (var schema in new[] { "security", "planning", "automation", "operations" })
        {
            if (await new NpgsqlCommand($"select max(version) from {schema}.migrations", connection).ExecuteScalarAsync() is not 1)
                throw new InvalidOperationException();
        }
    }

    private static async Task VerifyKit(NpgsqlConnection connection, Machine? replacement)
    {
        await using var owner = new NpgsqlCommand("select envelope from security.owner", connection);
        var envelope = Envelope.ReadOffline((byte[])(await owner.ExecuteScalarAsync())!);
        var key = Convert.FromBase64String(Console.ReadLine()!);
        byte[] dek;
        try
        {
            dek = envelope.Recover(key);
        }
        finally { CryptographicOperations.ZeroMemory(key); }

        try
        {
            await VerifyPlanning(connection, dek);
            await CheckAutomation(connection, dek, replacement);
            if (replacement != null)
                await ReplaceOwner(connection, envelope, dek, replacement);
        }
        finally { CryptographicOperations.ZeroMemory(dek); }
    }

    private static async Task VerifyPlanning(NpgsqlConnection connection, byte[] dek)
    {
        foreach (var (table, purpose) in new[] { ("items", "item"), ("history", "history") })
        {
            await using var q = new NpgsqlCommand($"select id,version,payload from planning.{table}", connection);
            await using var r = await q.ExecuteReaderAsync();
            long count = 0;
            while (await r.ReadAsync())
            {
                var plain = Crypto.Open(dek, $"{purpose}/{r.GetGuid(0)}/{r.GetInt32(1)}", (byte[])r[2]);
                CryptographicOperations.ZeroMemory(plain);
                count++;
            }
            Console.WriteLine($"{table} verified {count}");
        }
    }

    private static async Task ReplaceOwner(NpgsqlConnection connection, Envelope envelope, byte[] dek, Machine machine)
    {
        var updated = (await envelope.Wrap(Console.ReadLine()!, 5, dek)) with
        {
            Factor = null
        };
        await using var q = new NpgsqlCommand("update security.owner set envelope=$1", connection);
        q.Parameters.AddWithValue(machine.SignOwner(updated));
        await q.ExecuteNonQueryAsync();
        await new NpgsqlCommand("truncate security.muse,planning.outbox,operations.locks", connection).ExecuteNonQueryAsync();
    }

    private static async Task CheckAutomation(NpgsqlConnection connection, byte[] dek, Machine? replacement)
    {
        using var vault = new Vault(TimeProvider.System);
        vault.Start(dek, 60);
        List<RoutineSnapshot> definitions = [];
        await using (var read = new NpgsqlCommand("select id,version,snapshot from automation.routines order by id limit 65", connection))
        await using (var rows = await read.ExecuteReaderAsync())
        {
            while (await rows.ReadAsync())
            {
                var id = rows.GetGuid(0);
                var version = rows.GetInt32(1);
                var routine = vault.Decrypt<RoutineSnapshot>($"snapshot/{id}/{version}", (byte[])rows[2]);
                if (routine.Id != id || routine.Version != version || definitions.Count >= 64)
                    throw new CryptographicException();
                definitions.Add(routine);
            }
        }
        await using (var read = new NpgsqlCommand("select id,result from automation.runs where result is not null", connection))
        await using (var rows = await read.ExecuteReaderAsync())
        {
            while (await rows.ReadAsync())
            {
                var plain = Crypto.Open(dek, $"result/{rows.GetGuid(0)}", (byte[])rows[1]);
                CryptographicOperations.ZeroMemory(plain);
            }
        }
        if (replacement == null)
            return;
        foreach (var r in definitions)
        {
            var name = vault.Encrypt($"name/{r.Id}/{r.Version}", r.Name);
            var schedule = new Schedule(r.Id, r.Version, r.Kind, name, r.Cron, r.Zone, true, DateTimeOffset.UnixEpoch);
            await using var update = new NpgsqlCommand("update automation.routines set definition=$1 where id=$2", connection);
            update.Parameters.AddWithValue(replacement.Protect($"schedule/{r.Id}/{r.Version}", schedule));
            update.Parameters.AddWithValue(r.Id);
            await update.ExecuteNonQueryAsync();
        }
        // Keep historical results, destroy outstanding capabilities and require new requests.
        await new NpgsqlCommand("""
          update automation.runs set ticket=''::bytea, status=case
            when status in ('failed','cancelled','rejected','completed') then status else 'cancelled' end,
            finished_utc=coalesce(finished_utc,now())
          """, connection).ExecuteNonQueryAsync();
    }
}
