using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Activity;

// The idempotency entries in security.mcp_idempotency, one row for each user and key.
internal sealed class McpIdempotencyRecords(IDbContextFactory<SecurityDbContext> factory)
    : IMcpIdempotencyRecords
{
    public McpIdempotencyStore.Entry? Reserve(
        Guid user,
        McpIdempotencyStore.Entry entry,
        DateTimeOffset notBefore,
        int keep
    ) =>
        Run(db =>
        {
            db.McpIdempotency.Where(row => row.CreatedUtc <= notBefore).ExecuteDelete();
            var excess = db.McpIdempotency.Count(row => row.UserId == user) - keep + 1;
            if (excess > 0)
            {
                var oldest = db
                    .McpIdempotency.Where(row => row.UserId == user)
                    .OrderBy(row => row.CreatedUtc)
                    .Take(excess)
                    .Select(row => row.Key);
                db.McpIdempotency.Where(row => row.UserId == user && oldest.Contains(row.Key))
                    .ExecuteDelete();
            }
            db.McpIdempotency.Add(
                new McpIdempotencyEntry
                {
                    UserId = user,
                    Key = entry.Key,
                    Action = entry.Action,
                    Hash = entry.Hash,
                    CreatedUtc = entry.CreatedUtc,
                }
            );
            try
            {
                db.SaveChanges();
                return null;
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
            }
            var row = db
                .McpIdempotency.AsNoTracking()
                .SingleOrDefault(item => item.UserId == user && item.Key == entry.Key);
            return row == null
                ? throw new ApiErrorException("idempotency_unavailable", 503)
                : new McpIdempotencyStore.Entry(row.Key, row.Action, row.Hash, row.Result, row.CreatedUtc);
        });

    public void Complete(Guid user, string key, string? result) =>
        Run(db =>
        {
            db.McpIdempotency.Where(row => row.UserId == user && row.Key == key)
                .ExecuteUpdate(set => set.SetProperty(row => row.Result, result));
            return 0;
        });

    public void Abandon(Guid user, string key) =>
        Run(db =>
        {
            db.McpIdempotency.Where(row => row.UserId == user && row.Key == key && row.Result == null)
                .ExecuteDelete();
            return 0;
        });

    private T Run<T>(Func<SecurityDbContext, T> work)
    {
        try
        {
            using var db = factory.CreateDbContext();
            return work(db);
        }
        catch (Exception error)
            when (error is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            throw new ApiErrorException("idempotency_unavailable", 503);
        }
    }
}
