using DayByDay.Models.Planning.Dtos.Planner;
using DayByDay.Planning.Business.TaskItem.Commands.CopyProviderRecords;
using DayByDay.Planning.Business.TaskItem.Commands.DeleteProviderLists;
using DayByDay.Planning.Business.TaskItem.Commands.LinkProviderRecords;
using DayByDay.Planning.Business.TaskItem.Commands.PushEvents;
using DayByDay.Planning.Business.TaskItem.Commands.PushTaskLists;
using DayByDay.Planning.Business.TaskItem.Commands.PushTasks;
using DayByDay.Planning.Business.TaskItem.Commands.WatchProvider;
using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using DayByDay.Planning.Common.Persistence.DbContext;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Planning.Business.TaskItem.Commands.SyncProvider;

// One run of one user against one connected provider. It reads the provider and copies what changed, sends the local edits
// that the provider has not seen and keeps a watch channel open. Only records linked to this provider are read and sent.
// A record changed on both sides becomes a conflict and is never overwritten. A failed push waits with exponential backoff
// and is never dropped.
internal sealed class SyncProviderCommandHandler(
    ISender sender,
    IDbContextFactory<PlanningDbContext> factory,
    ICurrentUser user,
    TimeProvider clock
) : IRequestHandler<SyncProviderCommand, SyncReportDto?>
{
    public async Task<SyncReportDto?> Handle(SyncProviderCommand command, CancellationToken ct)
    {
        var provider = command.Provider;
        if (await provider.Read(ct) is not { } data)
        {
            return null;
        }
        var notes = new List<string>();
        if (await sender.Send(new LinkProviderRecordsCommand(provider, data, command.New), ct))
        {
            notes.Add(
                $"A different {provider.Name} account is connected, so your records are matched with it again."
            );
        }
        var copied = await sender.Send(
            new CopyProviderRecordsCommand(provider, data, Mode: ImportMode.Sync),
            ct
        );
        notes.AddRange(copied.Notes);
        await MarkRead(provider, ct);

        // The order matters: a task needs its list at the provider, and a list is deleted there after its tasks left it.
        IRequest<SyncStepResult>[] steps =
        [
            new PushTaskListsCommand(provider, command.New),
            new PushTasksCommand(provider, data, command.New),
            new PushEventsCommand(provider, command.New),
            new DeleteProviderListsCommand(provider, data),
        ];
        var (pushed, retrying, truncated) = (0, 0, 0);
        foreach (var step in steps)
        {
            var done = await sender.Send(step, ct);
            pushed += done.Pushed;
            retrying += done.Retrying;
            truncated += done.Truncated;
            notes.AddRange(done.Notes);
            if (done.Stopped)
            {
                notes.Add($"{provider.Name} asked to sign in again, so the rest waits for the next run.");
                break;
            }
        }
        if (await sender.Send(new WatchProviderCommand(provider), ct) is { } failure)
        {
            notes.Add($"The calendar watch could not start ({failure}), so the sync keeps polling.");
        }
        return new(
            true,
            copied.Created,
            copied.Updated,
            copied.Unchanged,
            copied.Skipped,
            pushed,
            retrying,
            0,
            truncated,
            notes.ToArray()
        );
    }

    // The poll interval counts from the last read.
    private async Task MarkRead(IPlanningProvider provider, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = await factory.CreateDbContextAsync(ct);
        await SyncCursors.Put(db, user.UserId, provider.Id, SyncCursors.LastPull, now.ToString("O"), now, ct);
        await db.SaveChangesAsync(ct);
    }
}
