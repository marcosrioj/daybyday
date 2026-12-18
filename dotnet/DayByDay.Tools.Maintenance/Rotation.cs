using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using System.Security.Cryptography;
using DayByDay.Automation.Common.Domain.Models;
using DayByDay.Security;
using Npgsql;

namespace DayByDay.Tools.Maintenance;

// Runs only inside Maintenance's advisory lock and single transaction. The CLI
// has already tested this exact backup against a disposable database.
internal static class Rotation
{
    public static async Task Run(NpgsqlConnection connection, Machine machine)
    {
        var backup = Guid.ParseExact(Console.ReadLine()!, "D");
        var phrase = Console.ReadLine()!;
        await using var claim = new NpgsqlCommand("""
            lock table security.owner, security.muse, planning.items, planning.history,
                automation.routines, automation.runs in access exclusive mode nowait
            """, connection);
        await claim.ExecuteNonQueryAsync();
        await using var check = new NpgsqlCommand("""
            select envelope from security.owner
            where exists(select from operations.backups where id=$1 and status='completed'
                and completed_utc between now() - interval '30 minutes' and now() and size_bytes > 128)
            and not exists(select from pg_stat_activity where datname=current_database() and usename='dayapp')
            and not exists(select from security.audit where correlation=$1 and scope='rotate-key')
            """, connection);
        check.Parameters.AddWithValue(backup);
        if (await check.ExecuteScalarAsync() is not byte[] raw)
            throw ApiErrorException.Denied;
        var owner = machine.Owner(raw);
        var current = await owner.Unlock(phrase);
        var next = RandomNumberGenerator.GetBytes(32);
        byte[] recovery = [];
        try
        {
            recovery = Convert.FromBase64String(Console.ReadLine()!);
            Verify(owner, current, recovery);
            var rotated = await owner.Wrap(phrase, owner.Idle, next);
            rotated = rotated with
            {
                Proof = Crypto.Seal(next, "sentinel", "DayByDay"u8),
                Recovery = Crypto.Seal(recovery, "kit", next)
            };
            Verify(rotated, next, recovery);
            foreach (var field in new[] { "item", "history", "schedule", "snapshot", "result" })
                await Rewrite(connection, field, machine, current, next);

            await using var update = new NpgsqlCommand("""
                update security.owner set envelope=$1
                """, connection);
            update.Parameters.AddWithValue(machine.SignOwner(rotated));
            if (await update.ExecuteNonQueryAsync() != 1)
                throw ApiErrorException.Conflict;
            await using var revoke = new NpgsqlCommand("delete from security.muse", connection);
            await revoke.ExecuteNonQueryAsync();
            await using var audit = new NpgsqlCommand("""
                insert into security.audit(scope,outcome,correlation) values('rotate-key','ok',$1)
                """, connection);
            audit.Parameters.AddWithValue(backup);
            await audit.ExecuteNonQueryAsync();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(current);
            CryptographicOperations.ZeroMemory(next);
            CryptographicOperations.ZeroMemory(recovery);
        }
    }

    private static void Verify(Envelope envelope, byte[] expected, byte[] recovery)
    {
        var opened = envelope.Recover(recovery);
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(expected, opened))
                throw ApiErrorException.Denied;
        }
        finally { CryptographicOperations.ZeroMemory(opened); }
    }

    private static byte[] Replace(byte[] from, byte[] to, string context, byte[] ciphertext)
    {
        var clear = Crypto.Open(from, context, ciphertext);
        try
        {
            return Crypto.Seal(to, context, clear);
        }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }

    private static async Task Rewrite(NpgsqlConnection connection, string field, Machine machine,
        byte[] from, byte[] to)
    {
        // A cursor freezes the row set. Only this page of ciphertext is buffered.
        var (select, update) = field switch
        {
            "item" => ("select id,version,payload from planning.items order by id",
                "update planning.items set payload=$1 where id=$2 and version=$3"),
            "history" => ("select id,version,payload from planning.history order by id,version",
                "update planning.history set payload=$1 where id=$2 and version=$3"),
            "snapshot" => ("select id,version,snapshot from automation.routines order by id",
                "update automation.routines set snapshot=$1 where id=$2 and version=$3"),
            "schedule" => ("select id,version,definition from automation.routines order by id",
                "update automation.routines set definition=$1 where id=$2 and version=$3"),
            "result" => ("select id,0,result from automation.runs where result is not null order by id",
                "update automation.runs set result=$1 where id=$2"),
            _ => throw new InvalidOperationException()
        };
        await using var cursor = new NpgsqlCommand("declare rotation_rows no scroll cursor for " + select, connection);
        await cursor.ExecuteNonQueryAsync();
        while (true)
        {
            List<(Guid Id, int Version, byte[] Value)> page = [];
            await using var fetch = new NpgsqlCommand("fetch forward 32 from rotation_rows", connection);
            await using (var rows = await fetch.ExecuteReaderAsync())
            {
                while (await rows.ReadAsync())
                    page.Add((rows.GetGuid(0), rows.GetInt32(1), (byte[])rows[2]));
            }
            if (page.Count == 0)
                break;
            foreach (var (id, version, value) in page)
            {
                var context = field == "result" ? $"result/{id}" : $"{field}/{id}/{version}";
                byte[] replacement;
                if (field == "schedule")
                {
                    var schedule = machine.Verify<Schedule>(context, value);
                    if (schedule.Id != id || schedule.Version != version)
                        throw ApiErrorException.Conflict;
                    var name = Replace(from, to, $"name/{id}/{version}", schedule.Name);
                    replacement = machine.Protect(context, schedule with
                    {
                        Name = name
                    });
                }
                else
                    replacement = Replace(from, to, context, value);
                await using var write = new NpgsqlCommand(update, connection);
                write.Parameters.AddWithValue(replacement);
                write.Parameters.AddWithValue(id);
                if (field != "result")
                    write.Parameters.AddWithValue(version);
                if (await write.ExecuteNonQueryAsync() != 1)
                    throw ApiErrorException.Conflict;
            }
        }
        await using var close = new NpgsqlCommand("close rotation_rows", connection);
        await close.ExecuteNonQueryAsync();
    }
}
