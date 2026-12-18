using System.Runtime.CompilerServices;
using DayByDay.Automation.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.DbContext;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Tools.Maintenance;

// Keep record selection and the authenticated context identical for verification and rotation.
internal static class ProtectedRecords
{
    internal sealed record Row(Guid Id, int Version, byte[] Value, string Context);

    public static IAsyncEnumerable<Row> Items(PlanningDbContext db, CancellationToken ct) =>
        Pages(
            (after, _) =>
                db
                    .Items.AsNoTracking()
                    .Where(item => after == null || item.Id > after)
                    .OrderBy(item => item.Id)
                    .Select(item => new Row(
                        item.Id,
                        item.Version,
                        item.Payload,
                        $"item/{item.Id}/{item.Version}"
                    )),
            ct
        );

    public static IAsyncEnumerable<Row> History(PlanningDbContext db, CancellationToken ct) =>
        Pages(
            (after, version) =>
                db
                    .History.AsNoTracking()
                    .Where(row =>
                        after == null || row.Id > after || (row.Id == after && row.Version > version)
                    )
                    .OrderBy(row => row.Id)
                    .ThenBy(row => row.Version)
                    .Select(row => new Row(
                        row.Id,
                        row.Version,
                        row.Payload,
                        $"history/{row.Id}/{row.Version}"
                    )),
            ct
        );

    public static IAsyncEnumerable<Row> Schedules(AutomationDbContext db, CancellationToken ct) =>
        Pages(
            (after, _) =>
                db
                    .Routines.AsNoTracking()
                    .Where(row => after == null || row.Id > after)
                    .OrderBy(row => row.Id)
                    .Select(row => new Row(
                        row.Id,
                        row.Version,
                        row.Definition,
                        $"schedule/{row.Id}/{row.Version}"
                    )),
            ct
        );

    public static IAsyncEnumerable<Row> Snapshots(AutomationDbContext db, CancellationToken ct) =>
        Pages(
            (after, _) =>
                db
                    .Routines.AsNoTracking()
                    .Where(row => after == null || row.Id > after)
                    .OrderBy(row => row.Id)
                    .Select(row => new Row(
                        row.Id,
                        row.Version,
                        row.Snapshot,
                        $"snapshot/{row.Id}/{row.Version}"
                    )),
            ct
        );

    public static IAsyncEnumerable<Row> Results(AutomationDbContext db, CancellationToken ct) =>
        Pages(
            (after, _) =>
                db
                    .Runs.AsNoTracking()
                    .Where(row => row.Result != null && (after == null || row.Id > after))
                    .OrderBy(row => row.Id)
                    .Select(row => new Row(row.Id, 0, row.Result!, $"result/{row.Id}")),
            ct
        );

    private static async IAsyncEnumerable<Row> Pages(
        Func<Guid?, int, IQueryable<Row>> query,
        [EnumeratorCancellation] CancellationToken ct
    )
    {
        // Close the reader before updates on the shared connection. Rotation leaves all ordering keys intact.
        const int pageSize = 32;
        Guid? after = null;
        var version = 0;
        while (true)
        {
            var page = await query(after, version).Take(pageSize).ToArrayAsync(ct);
            foreach (var row in page)
            {
                ct.ThrowIfCancellationRequested();
                yield return row;
            }
            if (page.Length < pageSize)
            {
                yield break;
            }

            after = page[^1].Id;
            version = page[^1].Version;
        }
    }
}
