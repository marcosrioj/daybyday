using DayByDay.Common.Infrastructure.Storage.Abstractions;
using DayByDay.Models.Security.Dtos.Admin;
using DayByDay.Security.Common.Domain;
using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Queries.GetStorage;

internal sealed class GetStorageQueryHandler(IObjectStore store, IEnumerable<IStorageArea> areas)
    : IRequestHandler<GetStorageQuery, StorageDto>
{
    public async Task<StorageDto> Handle(GetStorageQuery query, CancellationToken ct) =>
        await Describe(store, areas, ct);

    // The store's status and what each area holds. An area that cannot be read while the store is down shows as empty
    // and the status says why.
    internal static async Task<StorageDto> Describe(
        IObjectStore store,
        IEnumerable<IStorageArea> areas,
        CancellationToken ct
    )
    {
        var status = await store.Status(ct);
        var reports = new List<StorageAreaDto>();
        foreach (var area in areas.OrderBy(item => item.Name, StringComparer.Ordinal))
        {
            try
            {
                var report = await area.Report(ct);
                reports.Add(
                    new StorageAreaDto(
                        report.Name,
                        report.Objects,
                        report.Bytes,
                        report.Pending,
                        report.PendingBytes,
                        report.Unreferenced
                    )
                );
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                reports.Add(new StorageAreaDto(area.Name, 0, 0, 0, 0, 0));
            }
        }
        return new StorageDto(
            status.Provider,
            status.Location,
            status.Bucket,
            status.Provider != "none",
            status.Reachable,
            status.Problem,
            [.. reports]
        );
    }
}
