using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.BusinessRules;
using DayByDay.Planning.Business.TaskItem.Commands.CopyProviderRecords;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.ImportPlanning;

// The import is the pull half of the sync, for the first connected provider. Both read a provider the same way and copy
// its records with the same command.
internal sealed class ImportPlanningCommandHandler(
    ISender sender,
    IDbContextFactory<PlanningDbContext> factory,
    IEnumerable<IPlanningProvider> providers,
    ICurrentUser user
) : IRequestHandler<ImportPlanningCommand, ImportReportDto>
{
    public async Task<ImportReportDto> Handle(ImportPlanningCommand command, CancellationToken ct)
    {
        var provider = providers.FirstOrDefault(item => item.Account != null);
        if (provider != null && await provider.Read(ct) is { } data)
        {
            return await sender.Send(new CopyProviderRecordsCommand(provider, data, command.DryRun), ct);
        }
        await using var db = await factory.CreateDbContextAsync(ct);
        var counts = await PlanningCounts.Read(db, user.UserId, ct);
        return new(false, counts, new(0, 0, 0, 0, 0, 0, 0), counts, 0, 0, 0, 0, [SyncRules.NotConnected]);
    }
}
