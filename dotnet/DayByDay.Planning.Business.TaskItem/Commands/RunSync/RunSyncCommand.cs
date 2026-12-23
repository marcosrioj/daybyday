using DayByDay.Models.Planning.Dtos.Planner;
using MediatR;

namespace DayByDay.Planning.Business.TaskItem.Commands.RunSync;

// With OnlyIfDue, a run that is not due yet answers null and reads no provider.
internal sealed record RunSyncCommand(bool OnlyIfDue) : IRequest<SyncReportDto?>;
