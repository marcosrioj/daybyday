using DayByDay.Models.Security.Dtos.Admin;

namespace DayByDay.Security.Business.Session.Admin.Abstractions;

public interface IAdminService
{
    Task<AdminOverviewDto> Overview(CancellationToken ct);
    Task<VariablePageDto> Variables(CancellationToken ct);
    Task<bool> SetVariable(string name, string value, CancellationToken ct);
    Task<bool> ResetVariable(string name, CancellationToken ct);
    Task<StorageDto> Storage(CancellationToken ct);
    Task<bool> MoveStorage(string area, CancellationToken ct);
    Task<bool> SweepStorage(string area, CancellationToken ct);
}
