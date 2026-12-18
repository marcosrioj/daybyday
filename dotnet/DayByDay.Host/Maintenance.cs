using System.Security.Cryptography;
using DayByDay.Security;
using Npgsql;

namespace DayByDay.Host;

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
                if (await new NpgsqlCommand("select to_regclass('security.migrations') is null", connection).ExecuteScalarAsync() is true)
                {
                    await using var stream = typeof(Maintenance).Assembly.GetManifestResourceStream("DayByDay.Host.Migrations.001.sql")!;
                    using var input = new StreamReader(stream);
                    await new NpgsqlCommand(await input.ReadToEndAsync(), connection).ExecuteNonQueryAsync();
                }
                foreach (var schema in new[] { "security", "planning", "automation", "operations" })
                {
                    if (await new NpgsqlCommand($"select max(version) from {schema}.migrations", connection).ExecuteScalarAsync() is not 1)
                        throw new InvalidOperationException();
                }
                break;
            case "--verify-kit":
            case "--recover-kit":
                var raw = (byte[])(await new NpgsqlCommand("select envelope from security.owner", connection).ExecuteScalarAsync())!;
                var envelope = Envelope.ReadOffline(raw);
                var key = Convert.FromBase64String(Console.ReadLine()!);
                var dek = envelope.Recover(key);
                CryptographicOperations.ZeroMemory(key);
                try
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
                    if (operation == "--recover-kit")
                    {
                        var updated = await envelope.Wrap(Console.ReadLine()!, 5, dek);
                        await using var q = new NpgsqlCommand("update security.owner set envelope=$1", connection);
                        q.Parameters.AddWithValue(machine.SignOwner(updated));
                        await q.ExecuteNonQueryAsync();
                        await new NpgsqlCommand("truncate security.muse,automation.runs,automation.routines,planning.outbox,operations.locks", connection).ExecuteNonQueryAsync();
                    }
                }
                finally { CryptographicOperations.ZeroMemory(dek); }
                break;
            default:
                throw new ArgumentException();
        }
        await tx.CommitAsync();
        Console.WriteLine("OK");
    }
}
