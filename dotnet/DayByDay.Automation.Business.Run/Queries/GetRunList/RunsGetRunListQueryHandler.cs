using DayByDay.Automation.Business.Run.Models;
using DayByDay.Models.Automation.Dtos.Run;
using DayByDay.Security;
using MediatR;
using Npgsql;

namespace DayByDay.Automation.Business.Run.Queries.GetRunList;

public sealed class RunsGetRunListQueryHandler(NpgsqlDataSource db, Vault vault)
    : IRequestHandler<RunsGetRunListQuery, RunDto[]>
{
    public async Task<RunDto[]> Handle(RunsGetRunListQuery query, CancellationToken ct)
    {
        await using var command = db.CreateCommand("""
            select id, routine_id, scheduled_utc, finished_utc, status, result
            from automation.runs order by scheduled_utc desc, id limit 100
            """);
        await using var reader = await command.ExecuteReaderAsync(ct);
        List<RunDto> runs = [];
        while (await reader.ReadAsync(ct))
        {
            var id = reader.GetGuid(0);
            var summary = reader.IsDBNull(5) ? "" : vault.Decrypt<Outcome>($"result/{id}", (byte[])reader[5]).Summary;
            runs.Add(new(id, reader.GetGuid(1), reader.GetDateTime(2), reader.IsDBNull(3) ? null : reader.GetDateTime(3),
                reader.GetString(4), summary));
        }
        return runs.ToArray();
    }
}
