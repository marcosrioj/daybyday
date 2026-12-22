using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Commands.SweepStorage;

// Removes the stored files that no record names, for example the leftovers of a write that failed half way.
internal sealed class SweepStorageCommandHandler(IEnumerable<IStorageArea> areas, IChangeLog log)
    : IRequestHandler<SweepStorageCommand, bool>
{
    public async Task<bool> Handle(SweepStorageCommand command, CancellationToken ct)
    {
        var area = areas.FirstOrDefault(item =>
            string.Equals(item.Name, command.Area, StringComparison.Ordinal)
        ) ?? throw new ApiErrorException("storage_area_missing", 404);
        var removed = await area.Sweep(ct);
        await log.Record(
            "storage_sweep",
            $"area={area.Name}",
            new FieldChange(
                "removed",
                null,
                removed.ToString(System.Globalization.CultureInfo.InvariantCulture)
            )
        );
        return true;
    }
}
