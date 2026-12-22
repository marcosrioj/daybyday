using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.ImportPlanning;

// The import is the pull half of the sync, for the first connected provider. Both read a provider the same way and
// match records by their external ID in the same store.
internal sealed class ImportPlanningCommandHandler(
    IEnumerable<IPlanningProvider> providers,
    ImportStore store
) : IRequestHandler<ImportPlanningCommand, string>
{
    public async Task<string> Handle(ImportPlanningCommand request, CancellationToken ct)
    {
        var provider = providers.FirstOrDefault(item => item.Account != null);
        var data = provider == null ? null : await provider.Read(ct);
        return PlanningJson.Write(
            provider == null || data == null
                ? await store.Nothing(ct)
                : await store.Apply(provider, data, request.DryRun, ct)
        );
    }
}
