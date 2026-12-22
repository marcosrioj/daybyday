using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Telemetry;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Commands.MoveStorage;

// Moves the files an area still keeps outside the object store into it, each one checked by reading it back. Rows
// that fail stay where they are, and the next run tries them again.
internal sealed class MoveStorageCommandHandler(IEnumerable<IStorageArea> areas, IChangeLog log)
    : IRequestHandler<MoveStorageCommand, bool>
{
    public async Task<bool> Handle(MoveStorageCommand command, CancellationToken ct)
    {
        var area = areas.FirstOrDefault(item =>
            string.Equals(item.Name, command.Area, StringComparison.Ordinal)
        ) ?? throw new ApiErrorException("storage_area_missing", 404);
        var moved = await area.Move(ct);
        await log.Record(
            "storage_move",
            $"area={area.Name}",
            new FieldChange("moved", null, moved.ToString(System.Globalization.CultureInfo.InvariantCulture))
        );
        return true;
    }
}
