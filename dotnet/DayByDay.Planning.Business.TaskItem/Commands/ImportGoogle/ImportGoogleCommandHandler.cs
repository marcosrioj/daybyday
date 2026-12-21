using DayByDay.Planning.Business.TaskItem.Persistence;
using DayByDay.Planning.Business.TaskItem.Sync;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.ImportGoogle;

// The import is the pull half of the sync engine, so both read Google the same way and match records by Google ID
// in the same store.
internal sealed class ImportGoogleCommandHandler(IGoogleSync google, ImportStore store)
    : IRequestHandler<ImportGoogleCommand, string>
{
    public async Task<string> Handle(ImportGoogleCommand request, CancellationToken ct)
    {
        var data = await google.Read(ct);
        var report = await store.Apply(data, request.DryRun, ct);
        return PlanningJson.Write(report);
    }
}
