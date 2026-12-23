using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.SyncProvider;
using DayByDay.Planning.Business.TaskItem.Queries.GetSyncDue;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Planning.Common.Persistence.Entities;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.RunSync;

// Keeps one user's tasks and events in step with the providers they connected. The local database stays the source of
// truth. A run that the worker asks for while this user's run is already going is skipped, because that run is doing the
// work. A run the user asks for is refused with sync_busy instead of queued behind it.
internal sealed class RunSyncCommandHandler(
    ISender sender,
    IDbContextFactory<PlanningDbContext> factory,
    IEnumerable<IPlanningProvider> providers,
    SyncRuns runs,
    ICurrentUser user
) : IRequestHandler<RunSyncCommand, SyncReportDto?>
{
    public async Task<SyncReportDto?> Handle(RunSyncCommand command, CancellationToken ct)
    {
        using var lease = runs.TryEnter(user.UserId);
        if (lease == null)
        {
            return command.OnlyIfDue ? null : throw new ApiErrorException("sync_busy", 409);
        }
        if (command.OnlyIfDue && !await sender.Send(new GetSyncDueQuery(), ct))
        {
            return null;
        }
        var reports = new List<SyncReportDto>();
        foreach (var provider in providers.Where(provider => provider.Account != null).ToArray())
        {
            // New local records go to the first provider that could be read. The others only sync what is linked to them.
            if (await sender.Send(new SyncProviderCommand(provider, reports.Count == 0), ct) is { } report)
            {
                reports.Add(report);
            }
        }
        if (reports.Count == 0)
        {
            return new(false, 0, 0, 0, 0, 0, 0, 0, 0, [SyncRules.NotConnected]);
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        return new(
            true,
            reports.Sum(report => report.Created),
            reports.Sum(report => report.Updated),
            reports.Sum(report => report.Unchanged),
            reports.Sum(report => report.Skipped),
            reports.Sum(report => report.Pushed),
            reports.Sum(report => report.Retrying),
            await db.SyncQueue.CountAsync(
                row => row.UserId == user.UserId && row.State == SyncQueueEntry.Conflict,
                ct
            ),
            reports.Sum(report => report.Truncated),
            reports.SelectMany(report => report.Notes).Distinct().ToArray()
        );
    }
}
